using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Courses;
using Zenith.Application.Features.Exams;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) CA THI phía người làm bài: xem ca của mình, vào thi bằng mã, làm bài, xem kết quả.
///
/// ━━ AI ĐƯỢC VÀO MỘT CA ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • LUÔN phải nhập đúng mã vào thi (giám thị đọc tại phòng) — kể cả sinh viên của khoá.
///   • Ca gắn với một khoá học thì THÊM điều kiện đã ghi danh khoá đó (Admin thì luôn qua).
/// Biết đường dẫn của ca thi mà không có mã thì chỉ thấy phòng chờ, không thấy câu hỏi nào.
///
/// ━━ MÁY CHỦ GIỮ ĐỒNG HỒ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hạn nộp của mỗi người do ExamSessionRules.DeadlineOf tính từ StartedAt (giờ máy chủ). Trang làm
/// bài chỉ nhận "còn N giây". Nộp trễ quá dung sai thì bài gửi kèm bị BỎ, máy chủ chấm bản đã lưu tự
/// động gần nhất — sửa đồng hồ máy mình, chặn request nộp, hay sửa JavaScript đều không mua thêm
/// được giây nào.
/// </summary>
[Route("exam")]
public class ExamController : ZenithControllerBase
{
    public ExamController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");

        var bayGio = DateTime.UtcNow;
        var baiCuaToi = (await Uow.ExamSubmissions.FindAsync(b => b.UserId == toi, ct)).ToList();
        var maCaDaLam = baiCuaToi.Select(b => b.ExamSessionId).Distinct().ToList();

        // Ca thi hiện trong danh sách: (a) ca của khoá mình đã ghi danh, còn mở hoặc sắp mở (đóng trong
        // vòng 30 ngày gần đây thì vẫn hiện để xem lại); (b) mọi ca mình đã có bài làm, kể cả ca vào bằng mã.
        var maKhoa = (await Uow.Enrollments.FindAsync(e => e.UserId == toi, ct)).Select(e => e.CourseId).Distinct().ToList();
        var moc = bayGio.AddDays(-30);
        var ca = (await Uow.ExamSessions.FindAsync(
                s => (s.CourseId != null && maKhoa.Contains(s.CourseId.Value) && !s.IsCancelled && s.ClosesAt > moc) || maCaDaLam.Contains(s.Id), ct))
            .ToList();

        var maKhoaCuaCa = ca.Where(s => s.CourseId.HasValue).Select(s => s.CourseId!.Value).Distinct().ToList();
        var tenKhoa = maKhoaCuaCa.Count == 0
            ? new Dictionary<Guid, string>()
            : (await Uow.Courses.FindAsync(c => maKhoaCuaCa.Contains(c.Id), ct)).ToDictionary(c => c.Id, c => c.Title);

        return View("~/Views/Exam/Index.cshtml", new ExamStudentIndexViewModel
        {
            Sessions = ca
                .Select(s => new ExamStudentIndexViewModel.Row(ExamSessionInfo.From(s), ExamSessionRules.StateOf(s.OpensAt, s.ClosesAt, s.IsCancelled, bayGio), s.CourseId is Guid mk ? tenKhoa.GetValueOrDefault(mk) : null, baiCuaToi.FirstOrDefault(b => b.ExamSessionId == s.Id) is { } cua ? ExamSubmissionInfo.From(cua) : null))
                // Đang mở lên đầu, rồi sắp mở (gần nhất trước), rồi đã đóng (mới nhất trước).
                .OrderBy(r => r.State == ExamSessionRules.SessionState.Open ? 0 : r.State == ExamSessionRules.SessionState.Scheduled ? 1 : 2)
                .ThenBy(r => r.State == ExamSessionRules.SessionState.Scheduled ? r.Session.OpensAt.Ticks : -r.Session.ClosesAt.Ticks)
                .ToList()
        });
    }

    /// <summary>Gõ mã ở trang danh sách ⇒ tới phòng chờ của ca đó. Mã chỉ dùng để TÌM ca ở bước này; quyền vào được kiểm lại lúc bắt đầu.</summary>
    [HttpPost("join")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("examcode")]   // chống dò mã vào thi (6 ký tự): xem Program.cs
    public async Task<IActionResult> Join(string? code, CancellationToken ct)
    {
        if (CurrentUser.UserId == null) return RedirectToAction("Login", "Auth");

        var ma = ExamSessionRules.NormalizeCode(code);
        if (ma.Length != ExamSessionRules.CodeLength)
        {
            TempData["Error"] = $"Mã vào thi gồm {ExamSessionRules.CodeLength} ký tự.";
            return RedirectToAction(nameof(Index));
        }

        // Cùng một mã có thể từng được dùng cho ca cũ đã đóng ⇒ lấy ca MỚI NHẤT chưa bị huỷ.
        var ca = (await Uow.ExamSessions.FindAsync(s => s.AccessCode == ma && !s.IsCancelled, ct))
            .OrderByDescending(s => s.ClosesAt).FirstOrDefault();
        if (ca == null)
        {
            TempData["Error"] = "Không có ca thi nào dùng mã này. Kiểm tra lại từng ký tự (mã không có số 0, số 1, chữ O, I, L).";
            return RedirectToAction(nameof(Index));
        }
        return RedirectToAction(nameof(Lobby), new { sid = ca.Id });
    }

    [HttpGet("s/{sid:guid}")]
    public async Task<IActionResult> Lobby(Guid sid, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");

        var ca = await Uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return NotFound();

        var bai = await Uow.ExamSubmissions.FirstOrDefaultAsync(b => b.ExamSessionId == sid && b.UserId == toi, ct);

        // Người ngoài khoá vẫn XEM được phòng chờ (tên ca, giờ mở) nếu có đường dẫn — không có gì bí
        // mật ở đó — nhưng sẽ bị chặn ở bước Start. Người đã có bài làm thì luôn xem được.
        var khoa = ca.CourseId is Guid mk ? await Uow.Courses.GetByIdAsync(mk, ct) : null;
        return View("~/Views/Exam/Lobby.cshtml", new ExamLobbyViewModel
        {
            Session = ExamSessionInfo.From(ca),
            State = ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, DateTime.UtcNow),
            CourseTitle = khoa?.Title,
            QuestionCount = await Uow.ExamPaperItems.CountAsync(i => i.ExamPaperId == ca.ExamPaperId, ct),
            Mine = bai == null ? null : ExamSubmissionInfo.From(bai)
        });
    }

    [HttpPost("s/{sid:guid}/start")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("examcode")]   // chống dò mã vào thi (6 ký tự): xem Program.cs
    public async Task<IActionResult> Start(Guid sid, string? code, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");

        var ca = await Uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return NotFound();

        // Đã có bài làm (bấm đúp, quay lại bằng nút Back, mở tab thứ hai) ⇒ về đúng bài đó.
        var daCo = await Uow.ExamSubmissions.FirstOrDefaultAsync(b => b.ExamSessionId == sid && b.UserId == toi, ct);
        if (daCo != null) return RedirectToAction(nameof(Take), new { id = daCo.Id });

        var bayGio = DateTime.UtcNow;
        var trangThai = ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, bayGio);
        if (trangThai != ExamSessionRules.SessionState.Open)
        {
            TempData["Error"] = trangThai == ExamSessionRules.SessionState.Scheduled ? "Ca thi chưa mở." : "Ca thi đã đóng.";
            return RedirectToAction(nameof(Lobby), new { sid });
        }

        if (!ExamSessionRules.CodeMatches(code, ca.AccessCode))
        {
            TempData["Error"] = "Mã vào thi không đúng.";
            return RedirectToAction(nameof(Lobby), new { sid });
        }

        if (ca.CourseId is Guid maKhoa && !await CourseRules.CanOpenCourseAsync(Uow, maKhoa, toi, ct))
        {
            TempData["Error"] = "Ca thi này dành cho sinh viên đã ghi danh khoá học.";
            return RedirectToAction(nameof(Lobby), new { sid });
        }

        var paper = await Uow.ExamPapers.GetByIdAsync(ca.ExamPaperId, ct);
        if (paper == null) return NotFound();

        var soNguoiDaVao = await Uow.ExamSubmissions.CountAsync(b => b.ExamSessionId == sid, ct);
        var bai = new ExamSubmission
        {
            ExamSessionId = sid,
            UserId = toi,
            VersionNo = ExamSessionRules.NextVersion(soNguoiDaVao, paper.VersionCount),
            StartedAt = bayGio,
            TotalCount = await Uow.ExamPaperItems.CountAsync(i => i.ExamPaperId == paper.Id, ct)
        };

        try
        {
            await Uow.ExamSubmissions.AddAsync(bai, ct);
            await Uow.ActivityLogs.LogAsync(toi, "ExamStart:" + sid, null, ct);
            await Uow.SaveChangesAsync(ct);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            // Hai request bắt đầu gần như cùng lúc: request này thua ở chỉ mục duy nhất
            // (ExamSessionId, UserId). Bài của request kia đã được ghi — dùng nó.
            Uow.ClearTracking();
            var cuaKia = await Uow.ExamSubmissions.FirstOrDefaultAsync(b => b.ExamSessionId == sid && b.UserId == toi, ct);
            if (cuaKia == null) throw;
            return RedirectToAction(nameof(Take), new { id = cuaKia.Id });
        }

        return RedirectToAction(nameof(Take), new { id = bai.Id });
    }

    [HttpGet("take/{id:guid}")]
    public async Task<IActionResult> Take(Guid id, CancellationToken ct)
    {
        var nap = await NapBaiAsync(id, ct);
        if (nap == null) return NotFound();
        var (bai, ca, paper, items) = nap.Value;

        var bayGio = DateTime.UtcNow;
        var han = ExamSessionRules.DeadlineOf(bai.StartedAt, ca.DurationMinutes, ca.ClosesAt);

        if (bai.SubmittedAt != null) return RedirectToAction(nameof(Score), new { id });

        // 🔧 (đợt 24 — soát lỗi) Ca bị HUỶ cũng chốt bài như hết giờ: trước đây người đã vào thi vẫn
        // xem đề và lưu bài tới hết giờ của riêng họ dù giảng viên đã huỷ ca.
        if (ca.IsCancelled || ExamSessionRules.NeedsFinalize(bai.SubmittedAt, han, bayGio))
        {
            await ChotAsync(id, items, b => ExamGrading.ParseAnswers(b.AnswersJson), bayGio < han ? bayGio : han, tuDong: true, ct);
            return RedirectToAction(nameof(Score), new { id });
        }

        // Trang đề thi không được nằm lại trong bộ đệm trình duyệt: bấm Back sau khi nộp sẽ hiện lại
        // đề kèm một cái đồng hồ đã chết.
        HttpContext.Response.Headers.CacheControl = "no-store";

        var maDe = ExamPaperMap.VersionOf(paper, items, bai.VersionNo);
        return View("~/Views/Exam/Take.cshtml", new ExamTakeViewModel
        {
            Submission = ExamSubmissionInfo.From(bai),
            Session = ExamSessionInfo.From(ca),
            Paper = ExamPrintModel.Build(paper, items, maDe),
            Answers = ExamGrading.ParseAnswers(bai.AnswersJson),
            RemainingSeconds = ExamSessionRules.RemainingSeconds(han, bayGio)
        });
    }

    public sealed class SaveRequest
    {
        public Dictionary<string, string>? Answers { get; set; }
    }

    /// <summary>
    /// LƯU TỰ ĐỘNG: trang làm bài gọi mỗi khi người thi đổi một câu trả lời và định kỳ. Trả về số giây
    /// còn lại theo máy chủ để trang chỉnh đồng hồ của nó (đồng hồ JavaScript trôi khi tab bị ẩn).
    ///
    /// Trang gửi VỊ TRÍ HIỂN THỊ của phương án, không gửi chỉ số gốc — xem ExamGrading.FromDisplayed.
    /// </summary>
    [HttpPost("save/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Guid id, [FromBody] SaveRequest? body, CancellationToken ct)
    {
        var nap = await NapBaiAsync(id, ct);
        if (nap == null) return Json(new { success = false, message = "Không tìm thấy bài làm." });
        var (bai, ca, paper, items) = nap.Value;

        var bayGio = DateTime.UtcNow;
        var han = ExamSessionRules.DeadlineOf(bai.StartedAt, ca.DurationMinutes, ca.ClosesAt);

        if (ExamSessionRules.IsLocked(ca.IsCancelled, bai.SubmittedAt, han, bayGio))
            return Json(new { success = false, closed = true, remaining = 0, message = ca.IsCancelled ? "Ca thi đã bị huỷ." : "Đã hết giờ làm bài." });

        var khoa = ExamPaperMap.GradingKey(items);
        var guiLen = ExamGrading.FromDisplayed(DocCauTraLoi(body?.Answers), khoa, ThuTuPhuongAn(paper, items, bai));
        if (guiLen.Count > 0)
        {
            var gop = ExamGrading.Merge(ExamGrading.ParseAnswers(bai.AnswersJson), guiLen);
            bai.AnswersJson = ExamGrading.SerializeAnswers(ExamGrading.Sanitize(gop, khoa));
            bai.UpdatedAt = bayGio;

            // Dấu phiên bản dòng (ExamSubmission.RowVersion): nếu giữa lúc đọc và lúc ghi có một lượt
            // khác đã ghi (lượt NỘP BÀI, hoặc lượt lưu của tab thứ hai) thì lượt này bị từ chối chứ
            // không đè lên. Trang sẽ gửi lại các câu chưa lưu ở lượt sau.
            if (!await Uow.TrySaveChangesAsync(ct))
            {
                Uow.ClearTracking();
                var moi = await Uow.ExamSubmissions.FirstOrDefaultAsync(b => b.Id == id, ct);
                var daNop = moi == null || moi.SubmittedAt != null;
                return Json(new { success = false, closed = daNop, remaining = daNop ? 0 : ExamSessionRules.RemainingSeconds(han, bayGio) });
            }
        }

        return Json(new { success = true, remaining = ExamSessionRules.RemainingSeconds(han, bayGio) });
    }

    /// <summary>
    /// NỘP BÀI. <c>answersJson</c> là toàn bộ câu trả lời trên trang lúc bấm nộp (vị trí hiển thị), do
    /// exam.js gom. Nếu script không chạy được thì trường đó rỗng — khi ấy đọc thẳng các ô
    /// <c>q-{mã câu}</c> của biểu mẫu, để người thi không nộp phải một bài trắng.
    /// </summary>
    [HttpPost("submit/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(Guid id, string? answersJson, CancellationToken ct)
    {
        var nap = await NapBaiAsync(id, ct);
        if (nap == null) return NotFound();
        var (bai, ca, paper, items) = nap.Value;

        if (bai.SubmittedAt != null) return RedirectToAction(nameof(Score), new { id });

        var bayGio = DateTime.UtcNow;
        var han = ExamSessionRules.DeadlineOf(bai.StartedAt, ca.DurationMinutes, ca.ClosesAt);

        if (!ca.IsCancelled && ExamSessionRules.AcceptsPayload(han, bayGio))
        {
            var khoa = ExamPaperMap.GradingKey(items);
            var tho = ExamGrading.ParseAnswers(answersJson);
            foreach (var cau in items)
            {
                if (tho.ContainsKey(cau.Id)) continue;
                if (Request.Form.TryGetValue("q-" + cau.Id, out var giaTri) && giaTri.Count > 0) tho[cau.Id] = giaTri[0] ?? string.Empty;
            }
            var guiLen = ExamGrading.FromDisplayed(tho, khoa, ThuTuPhuongAn(paper, items, bai));

            // Gộp bản gửi kèm vào bản đã lưu tự động (xem ExamGrading.Merge) rồi mới lọc và chấm.
            await ChotAsync(id, items, b => ExamGrading.Sanitize(ExamGrading.Merge(ExamGrading.ParseAnswers(b.AnswersJson), guiLen), khoa), bayGio < han ? bayGio : han, tuDong: false, ct);
        }
        else
        {
            // Trễ quá dung sai (hoặc ca đã bị huỷ): KHÔNG nhận bài gửi kèm — chấm bản lưu tự động gần nhất còn trong hạn.
            await ChotAsync(id, items, b => ExamGrading.ParseAnswers(b.AnswersJson), bayGio < han ? bayGio : han, tuDong: true, ct);
            TempData["Error"] = ca.IsCancelled
                ? "Ca thi đã bị huỷ nên bài không được nhận thêm."
                : "Bài nộp sau khi hết giờ nên hệ thống chấm theo bản đã lưu tự động gần nhất.";
        }

        return RedirectToAction(nameof(Score), new { id });
    }

    [HttpGet("result/{id:guid}")]
    public async Task<IActionResult> Score(Guid id, CancellationToken ct)
    {
        var nap = await NapBaiAsync(id, ct);
        if (nap == null) return NotFound();
        var (bai, ca, paper, items) = nap.Value;

        var bayGio = DateTime.UtcNow;
        var han = ExamSessionRules.DeadlineOf(bai.StartedAt, ca.DurationMinutes, ca.ClosesAt);
        if (bai.SubmittedAt == null)
        {
            if (!ca.IsCancelled && !ExamSessionRules.NeedsFinalize(bai.SubmittedAt, han, bayGio)) return RedirectToAction(nameof(Take), new { id });
            var chot = await ChotAsync(id, items, b => ExamGrading.ParseAnswers(b.AnswersJson), bayGio < han ? bayGio : han, tuDong: true, ct);
            if (chot == null) return NotFound();
            bai = chot;
        }

        HttpContext.Response.Headers.CacheControl = "no-store";

        var duocXem = ExamSessionRules.CanSeeResult(ca.ShowResultImmediately, ca.IsCancelled, ca.ClosesAt, bayGio);

        var vm = new ExamResultViewModel { Submission = ExamSubmissionInfo.From(bai), Session = ExamSessionInfo.From(ca), CanSeeResult = duocXem };
        if (duocXem)
        {
            // Bài xem lại hiện theo ĐÚNG mã đề người đó đã làm — cùng thứ tự câu, cùng chữ cái phương án.
            var maDe = ExamPaperMap.VersionOf(paper, items, bai.VersionNo);
            var cham = ExamGrading.Grade(ExamPaperMap.GradingKey(items), ExamGrading.ParseAnswers(bai.AnswersJson));
            vm.Paper = ExamPrintModel.Build(paper, items, maDe);
            vm.ByItem = cham.Items.ToDictionary(x => x.Id);
            vm.Explanations = items.ToDictionary(i => i.Id, i => i.Explanation);
        }
        return View("~/Views/Exam/Result.cshtml", vm);
    }

    // ── phần dùng chung ───────────────────────────────────────────────────────────────────────────

    /// <summary>Nạp bài làm (bản được THEO DÕI để sửa) kèm ca, đề và câu hỏi. Null nếu không phải bài của người đang đăng nhập.</summary>
    private async Task<(ExamSubmission Bai, ExamSession Ca, ExamPaper Paper, List<ExamPaperItem> Items)?> NapBaiAsync(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return null;

        var bai = await Uow.ExamSubmissions.GetByIdAsync(id, ct);
        if (bai == null || bai.UserId != toi) return null;

        var ca = await Uow.ExamSessions.GetByIdAsync(bai.ExamSessionId, ct);
        if (ca == null) return null;
        var paper = await Uow.ExamPapers.GetByIdAsync(ca.ExamPaperId, ct);
        if (paper == null) return null;

        var items = ExamPaperMap.Ordered(await Uow.ExamPaperItems.FindAsync(i => i.ExamPaperId == paper.Id, ct));
        return (bai, ca, paper, items);
    }

    private static Dictionary<Guid, int[]> ThuTuPhuongAn(ExamPaper paper, List<ExamPaperItem> items, ExamSubmission bai)
        => ExamPaperMap.OptionOrders(ExamPaperMap.VersionOf(paper, items, bai.VersionNo));

    /// <summary>
    /// Chấm và đóng một bài làm. Trả về bài đã chốt (null nếu bài biến mất giữa chừng).
    ///
    /// 🔧 (đợt 24 — soát lỗi) Nhận MÃ bài và một HÀM tính câu trả lời từ bản đang lưu, không nhận sẵn
    /// thực thể + từ điển như bản đầu: nếu lượt ghi thua một lượt lưu tự động đến trước (RowVersion đã
    /// đổi) thì phải đọc lại bài và TÍNH LẠI trên bản mới — chấm trên bản cũ là bỏ rơi câu trả lời mà
    /// lượt lưu kia vừa ghi. Bài đã được lượt khác chốt thì giữ nguyên, không chốt lần hai.
    /// </summary>
    private async Task<ExamSubmission?> ChotAsync(Guid id, List<ExamPaperItem> items, Func<ExamSubmission, Dictionary<Guid, string>> layCauTraLoi, DateTime nopLuc, bool tuDong, CancellationToken ct)
    {
        var khoa = ExamPaperMap.GradingKey(items);
        for (var lan = 0; lan < 4; lan++)
        {
            var bai = await Uow.ExamSubmissions.GetByIdAsync(id, ct);
            if (bai == null) return null;
            if (bai.SubmittedAt != null) return bai;

            var cauTraLoi = layCauTraLoi(bai);
            var kq = ExamGrading.Grade(khoa, cauTraLoi);
            bai.AnswersJson = ExamGrading.SerializeAnswers(cauTraLoi);
            bai.Score = kq.Score;
            bai.CorrectCount = kq.Correct;
            bai.TotalCount = kq.Total;
            bai.SubmittedAt = nopLuc;
            bai.AutoSubmitted = tuDong;
            bai.UpdatedAt = DateTime.UtcNow;
            await Uow.ActivityLogs.LogAsync(bai.UserId, $"ExamSubmit:{bai.ExamSessionId}:{kq.Score.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}", null, ct);

            if (await Uow.TrySaveChangesAsync(ct)) return bai;
            Uow.ClearTracking();   // bỏ cả dòng nhật ký vừa thêm; vòng sau thêm lại
        }
        throw new InvalidOperationException("Không chốt được bài làm sau nhiều lần thử vì bài liên tục bị ghi đồng thời.");
    }

    private static Dictionary<Guid, string> DocCauTraLoi(Dictionary<string, string>? tho)
    {
        var ketQua = new Dictionary<Guid, string>();
        if (tho == null) return ketQua;
        foreach (var kv in tho)
            if (Guid.TryParse(kv.Key, out var ma)) ketQua[ma] = kv.Value ?? string.Empty;
        return ketQua;
    }
}
