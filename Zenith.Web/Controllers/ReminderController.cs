using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Quizzes;   // 🆕 (đợt 54.1) DailyChallengeRules
using Zenith.Application.Features.Reminders;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) LỊCH HỌC — người học tự đặt giờ cho từng bài (tài liệu, quiz, ôn thẻ
/// hoặc việc tự ghi). Tới giờ, chuông thông báo réo "⏰ Đến giờ học" (xem NotificationController).
///
/// Luật (kiểm dữ liệu, lặp lại, url an toàn) nằm ở ReminderRules — controller chỉ đổi giờ,
/// dựng url đích và gọi kho dữ liệu. Không tạo command handler riêng: bốn thao tác CRUD đơn giản,
/// cùng lý do ZenithControllerBase để lộ Uow.
/// </summary>
// 🆕 (2026-12-24, đợt 61) Thuộc nhóm mục phụ: công tắc Features:Extras tắt ⇒ 404 (FeatureGateMiddleware).
[Zenith.Web.Helpers.ExtraFeature]
public class ReminderController : ZenithControllerBase
{
    public ReminderController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    // 🔧 (2026-12-13, đợt 54.1) Nhận công tắc nhóm chức năng: tắt nhóm game ⇒ bộ chọn quiz không có bài thử thách.
    public async Task<IActionResult> Index([FromServices] FeatureFlags tinhNang, string? kind = null, Guid? targetId = null, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var lich = await Uow.StudyReminders.GetActiveByUserAsync(userId, ct);
        var docs = (await Uow.Documents.GetByUserIdAsync(userId, ct)).Where(d => d.Status == DocumentStatus.Ready).ToList();
        var quizzes = await Uow.Quizzes.GetByUserIdAsync(userId, ct);

        // Gợi ý sẵn giờ = tròn giờ kế tiếp (VD 19:40 ⇒ 20:00). Ô trống bắt người dùng tự gõ
        // cả ngày lẫn giờ; gợi ý sai thì sửa một con số, gợi ý đúng thì bấm Lưu luôn.
        var bayGio = VietnamTime.Now;
        var goiY = new DateTime(bayGio.Year, bayGio.Month, bayGio.Day, bayGio.Hour, 0, 0).AddHours(1);

        // 🆕 (2026-09-13, đợt 12) ĐỀ NGHỊ LỊCH ÔN. Ba dữ kiện đều đã có sẵn trong hệ thống:
        // thẻ tới hạn (FSRS), chủ đề yếu (WeaknessEngine), khung giờ học hiệu quả (nhật ký).
        // PlanSuggester chỉ ghép chúng lại — mọi phép quyết định nằm ở đó và có test.
        var soTheDenHan = await Uow.Flashcards.CountDueAsync(userId, ct);
        var luotLamBai = await Uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        var chuDeYeu = luotLamBai.Count == 0
            ? new List<PlanSuggester.WeakTopic>()
            : Zenith.Application.Features.Analysis.Queries.GetWeaknessReportQueryHandler.BuildReport(luotLamBai)
                .TopicStats.Select(t => new PlanSuggester.WeakTopic(t.Topic, t.AdjustedPercent, t.TotalQuestions, t.UpperBound, t.IsConfident)).ToList();
        var khungGio = await Uow.ActivityLogs.GetBestStudyHourAsync(userId, ct);
        var deNghi = PlanSuggester.Build(soTheDenHan, chuDeYeu, khungGio, bayGio, lich.Count,
            lich.Select(r => r.Title).ToList());

        return View(new ReminderPageViewModel
        {
            Suggestions = deNghi,
            Reminders = lich.Select(r => new ReminderPageViewModel.Row(
                r.Id, r.Title, r.TargetKind, r.Url, VietnamTime.FromUtc(r.DueAtUtc), r.Repeat, r.Note,
                r.DueAtUtc <= DateTime.UtcNow)).ToList(),
            Documents = docs.Select(d => (d.Id, d.Title)).ToList(),
            Quizzes = quizzes.Where(q => !DailyChallengeRules.HiddenFromLists(tinhNang.Gamification, q.Title)).Select(q => (q.Id, q.Title)).ToList(),
            PrefillKind = kind is not null && ReminderRules.Kinds.Contains(kind) ? kind : "flashcards",
            PrefillTargetId = targetId,
            SuggestedLocal = goiY
        });
    }

    /// <summary>
    /// 🆕 (2026-09-13, đợt 12) Nhận MỘT đề nghị của PlanSuggester thành lịch thật.
    ///
    /// Máy chủ DỰNG LẠI danh sách đề nghị rồi mới lưu, thay vì tin vào tiêu đề/giờ do trình
    /// duyệt gửi lên: form nằm trong tay người dùng, gửi gì cũng được. Dựng lại thì lịch lưu
    /// xuống luôn là thứ hệ thống thật sự đề nghị — và nếu dữ liệu đã đổi (vừa ôn hết thẻ ở
    /// tab khác) thì đề nghị cũ biến mất, đúng như nó nên vậy.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplySuggestion(string title, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var lich = await Uow.StudyReminders.GetActiveByUserAsync(userId, ct);
        var soTheDenHan = await Uow.Flashcards.CountDueAsync(userId, ct);
        var luotLamBai = await Uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        var chuDeYeu = luotLamBai.Count == 0
            ? new List<PlanSuggester.WeakTopic>()
            : Zenith.Application.Features.Analysis.Queries.GetWeaknessReportQueryHandler.BuildReport(luotLamBai)
                .TopicStats.Select(t => new PlanSuggester.WeakTopic(t.Topic, t.AdjustedPercent, t.TotalQuestions, t.UpperBound, t.IsConfident)).ToList();
        var khungGio = await Uow.ActivityLogs.GetBestStudyHourAsync(userId, ct);

        var deNghi = PlanSuggester.Build(soTheDenHan, chuDeYeu, khungGio, VietnamTime.Now, lich.Count,
                        lich.Select(r => r.Title).ToList())
                     // Khớp theo TIÊU ĐỀ trước, và nếu không thấy thì theo LOẠI. Lý do: tiêu đề đề nghị
                     // ôn thẻ có kèm số lượng ("Ôn 12 thẻ đến hạn"); người học vừa ôn vài thẻ ở tab khác
                     // là con số đổi, tiêu đề không còn khớp và họ nhận thông báo "đề nghị không còn phù
                     // hợp" cho một việc vẫn hoàn toàn hợp lý.
                     .ToList();
        var chon = deNghi.FirstOrDefault(s => s.Title == title)
                   ?? deNghi.FirstOrDefault(s => s.Kind == "flashcards" && title.StartsWith("Ôn ", StringComparison.Ordinal) && title.EndsWith("thẻ đến hạn", StringComparison.Ordinal));
        if (chon == null) { TempData["Error"] = "Đề nghị này không còn phù hợp nữa — hãy tải lại trang."; return RedirectToAction("Index"); }
        var deNghiChon = chon;

        var dueUtc = VietnamTime.ToUtc(deNghiChon.WhenLocal);
        var loi = ReminderRules.Validate(deNghiChon.Title, deNghiChon.Kind, dueUtc, deNghiChon.Repeat, deNghiChon.Reason, lich.Count, DateTime.UtcNow);
        if (loi.Count > 0) { TempData["Error"] = string.Join(" ", loi); return RedirectToAction("Index"); }

        await Uow.StudyReminders.AddAsync(new StudyReminder
        {
            UserId = userId,
            Title = deNghiChon.Title,
            TargetKind = deNghiChon.Kind,
            Url = deNghiChon.Url,
            DueAtUtc = dueUtc,
            Repeat = deNghiChon.Repeat,
            Note = deNghiChon.Reason
        }, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã thêm \"{deNghiChon.Title}\" lúc {deNghiChon.WhenLocal:HH:mm dd/MM}.";
        return RedirectToAction("Index");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ReminderFormModel form, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var nowUtc = DateTime.UtcNow;

        // Dựng url đích và KIỂM QUYỀN SỞ HỮU đích ngay ở đây. Không kiểm thì người dùng A tự sửa
        // form gửi Id quiz của B, lịch vẫn lưu và bấm vào sẽ ra trang "không tìm thấy" — không lộ
        // dữ liệu (các trang đích tự kiểm quyền), nhưng lịch hỏng từ lúc sinh ra.
        string url; string tenMacDinh;
        switch (form.Kind)
        {
            case "document":
                var doc = form.TargetId is Guid did ? await Uow.Documents.GetByIdAsync(did, ct) : null;
                // Tài liệu khoá học cũng đặt lịch được (CourseRules), không chỉ tài liệu cá nhân.
                if (doc is null || !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(Uow, doc, userId, ct)) { TempData["Error"] = "Hãy chọn một tài liệu bạn đang học."; return RedirectToAction("Index"); }
                url = $"/document/read/{doc.Id}"; tenMacDinh = $"Đọc lại \"{doc.Title}\"";
                break;
            case "quiz":
                var quiz = form.TargetId is Guid qid ? await Uow.Quizzes.GetByIdAsync(qid, ct) : null;
                if (quiz is null || !await Zenith.Application.Features.Courses.CourseRules.CanReadQuizAsync(Uow, quiz, userId, ct)) { TempData["Error"] = "Hãy chọn một quiz bạn đang học."; return RedirectToAction("Index"); }
                url = $"/quiz/take/{quiz.Id}"; tenMacDinh = $"Làm quiz \"{quiz.Title}\"";
                break;
            case "flashcards":
                url = "/flashcard/review"; tenMacDinh = "Ôn thẻ đến hạn";
                break;
            default:
                url = "/dashboard"; tenMacDinh = "";
                break;
        }

        var title = string.IsNullOrWhiteSpace(form.Title) ? tenMacDinh : form.Title.Trim();
        if (title.Length > ReminderRules.MaxTitle) title = title[..ReminderRules.MaxTitle];   // tên tài liệu dài làm tên mặc định dài theo
        var dueUtc = VietnamTime.ToUtc(form.DueLocal);
        var soDangCho = (await Uow.StudyReminders.GetActiveByUserAsync(userId, ct)).Count;

        var loi = ReminderRules.Validate(title, form.Kind, dueUtc, form.Repeat, form.Note, soDangCho, nowUtc);
        if (!ReminderRules.IsSafeLocalUrl(url)) loi.Add("Đường dẫn bài học không hợp lệ.");
        if (loi.Count > 0) { TempData["Error"] = string.Join(" ", loi); return RedirectToAction("Index", new { kind = form.Kind, targetId = form.TargetId }); }

        await Uow.StudyReminders.AddAsync(new StudyReminder
        {
            UserId = userId,
            Title = title,
            TargetKind = form.Kind!,
            TargetId = form.TargetId,
            Url = url,
            DueAtUtc = dueUtc,
            Repeat = form.Repeat,
            Note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim()
        }, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã đặt lịch \"{title}\" lúc {VietnamTime.FromUtc(dueUtc):HH:mm dd/MM}. Chuông sẽ báo khi tới giờ.";
        return RedirectToAction("Index");
    }

    /// <summary>
    /// Đánh dấu ĐÃ HỌC. Lịch một lần ⇒ ghi DoneAtUtc. Lịch lặp ⇒ dời sang lần kế tiếp
    /// (ReminderRules.NextOccurrence), không bao giờ "xong" hẳn.
    ///
    /// Được gọi từ hai nơi: form trên trang Lịch học (chuyển hướng lại) và chuông thông báo
    /// qua zenithFetch khi người học bấm "Đến giờ học" (trả JSON). Cả hai đều POST có token
    /// chống CSRF — không dùng GET, vì một thẻ &lt;img src&gt; trên trang lạ cũng gọi được GET.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Done(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();
        var r = await Uow.StudyReminders.GetByIdAsync(id, ct);
        if (r is null || r.UserId != userId) return LaJson() ? NotFound() : RedirectToAction("Index");

        var nowUtc = DateTime.UtcNow;
        var ke = ReminderRules.NextOccurrence(r.DueAtUtc, r.Repeat, nowUtc);
        if (ke is DateTime moc) r.DueAtUtc = moc; else r.DoneAtUtc = nowUtc;
        await Uow.StudyReminders.UpdateAsync(r, ct);
        await Uow.SaveChangesAsync(ct);

        if (LaJson()) return Json(new { ok = true, url = r.Url });
        TempData["Success"] = ke is DateTime k ? $"Tốt lắm! Lần sau: {VietnamTime.FromUtc(k):HH:mm dd/MM}." : "Tốt lắm! Đã hoàn thành buổi học.";
        return RedirectToAction("Index");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var r = await Uow.StudyReminders.GetByIdAsync(id, ct);
        if (r is not null && r.UserId == userId)
        {
            await Uow.StudyReminders.DeleteAsync(r, ct);
            await Uow.SaveChangesAsync(ct);
            TempData["Success"] = "Đã xoá lịch học.";
        }
        return RedirectToAction("Index");
    }

    // ══════════════════════════════════════════════════════════════════════════════════════
    // 🆕 (2026-09-15, đợt 14) LỊCH ÔN NGƯỢC TỪ NGÀY THI
    //
    // Hai hành động, cùng một hàm dựng lịch: GET chỉ XEM TRƯỚC (không ghi gì), POST dựng LẠI
    // đúng lịch đó rồi mới lưu. Cùng nguyên tắc với ApplySuggestion — không tin danh sách buổi
    // do trình duyệt gửi lên, vì form nằm trong tay người dùng và họ có thể sửa giờ, sửa tiêu
    // đề, hoặc nhân bản một buổi thành ba mươi buổi.
    // ══════════════════════════════════════════════════════════════════════════════════════

    /// <summary>Gom ba dữ kiện mà ExamCountdown cần. Dùng chung cho cả xem trước lẫn lúc lưu —
    /// hai đường phải nhìn cùng một dữ liệu, nếu không lịch lưu xuống sẽ khác lịch đã xem.</summary>
    private async Task<(int DueCards, List<PlanSuggester.WeakTopic> Weak, int? BestHour, int Active)>
        ThuThapDuLieuAsync(Guid userId, CancellationToken ct)
    {
        var lich = await Uow.StudyReminders.GetActiveByUserAsync(userId, ct);
        var soTheDenHan = await Uow.Flashcards.CountDueAsync(userId, ct);
        var luotLamBai = await Uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        var chuDeYeu = luotLamBai.Count == 0
            ? new List<PlanSuggester.WeakTopic>()
            : Zenith.Application.Features.Analysis.Queries.GetWeaknessReportQueryHandler.BuildReport(luotLamBai)
                .TopicStats.Select(t => new PlanSuggester.WeakTopic(t.Topic, t.AdjustedPercent, t.TotalQuestions, t.UpperBound, t.IsConfident)).ToList();
        var khungGio = await Uow.ActivityLogs.GetBestStudyHourAsync(userId, ct);
        return (soTheDenHan, chuDeYeu, khungGio, lich.Count);
    }

    /// <summary>Dựng URL luyện đề, CÓ KIỂM QUYỀN. Quiz không đọc được ⇒ null, lịch lùi về /quiz.</summary>
    private async Task<string?> UrlLuyenDeAsync(Guid userId, Guid? quizId, CancellationToken ct)
    {
        if (quizId is not Guid id) return null;
        var quiz = await Uow.Quizzes.GetByIdAsync(id, ct);
        if (quiz is null || !await Zenith.Application.Features.Courses.CourseRules.CanReadQuizAsync(Uow, quiz, userId, ct))
            return null;
        return $"/quiz/take/{quiz.Id}";
    }

    /// <summary>Trang Lịch ôn thi. Có <paramref name="examDate"/> thì xem trước luôn, không ghi gì.</summary>
    // 🔧 (2026-12-13, đợt 54.1) Như Index: tắt nhóm game ⇒ ô "luyện đề nào" không có bài thử thách.
    public async Task<IActionResult> Exam([FromServices] FeatureFlags tinhNang, DateTime? examDate = null, Guid? quizId = null, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var quizzes = await Uow.Quizzes.GetByUserIdAsync(userId, ct);
        var vm = new ExamPlanViewModel
        {
            ExamDate = examDate,
            QuizId = quizId,
            Quizzes = quizzes.Where(q => q.IsActive && q.TotalQuestions > 0 && !DailyChallengeRules.HiddenFromLists(tinhNang.Gamification, q.Title))
                             .Select(q => (q.Id, q.Title)).ToList()
        };

        var (theDenHan, chuDeYeu, khungGio, dangCho) = await ThuThapDuLieuAsync(userId, ct);
        vm.ActiveReminders = dangCho;

        if (examDate is DateTime ngay)
            vm.Plan = ExamCountdown.Build(ngay, VietnamTime.Now, chuDeYeu, theDenHan,
                await UrlLuyenDeAsync(userId, quizId, ct), khungGio, dangCho);

        return View(vm);
    }

    /// <summary>Biến lịch vừa xem trước thành lời nhắc thật.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateExamPlan(DateTime examDate, Guid? quizId, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var (theDenHan, chuDeYeu, khungGio, dangCho) = await ThuThapDuLieuAsync(userId, ct);
        var ke = ExamCountdown.Build(examDate, VietnamTime.Now, chuDeYeu, theDenHan,
            await UrlLuyenDeAsync(userId, quizId, ct), khungGio, dangCho);

        if (ke.Sessions.Count == 0)
        {
            TempData["Error"] = ke.Problems.Count > 0 ? string.Join(" ", ke.Problems) : "Không xếp được buổi ôn nào.";
            return RedirectToAction("Exam", new { examDate = examDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), quizId });
        }

        // Kiểm từng buổi bằng ĐÚNG bộ luật mà form thủ công dùng. ExamCountdown đã tự giới hạn
        // số buổi, nhưng luật là của ReminderRules — để hai nơi tự kiểm theo cách riêng là cách
        // chắc chắn nhất để chúng lệch nhau sau vài lần sửa.
        var nowUtc = DateTime.UtcNow;
        var daThem = 0;
        var boQua = 0;
        foreach (var b in ke.Sessions)
        {
            var dueUtc = VietnamTime.ToUtc(b.WhenLocal);
            var loi = ReminderRules.Validate(b.Title, b.Kind, dueUtc, 0, b.Reason, dangCho + daThem, nowUtc);
            if (!ReminderRules.IsSafeLocalUrl(b.Url)) loi.Add("url");
            if (loi.Count > 0) { boQua++; continue; }

            await Uow.StudyReminders.AddAsync(new StudyReminder
            {
                UserId = userId,
                Title = b.Title,
                TargetKind = b.Kind,
                Url = b.Url,
                DueAtUtc = dueUtc,
                Repeat = 0,          // lịch ôn thi KHÔNG lặp: nó chạy tới ngày thi rồi thôi
                Note = b.Reason
            }, ct);
            daThem++;
        }

        // Một lần lưu cho cả lịch: thêm được nửa lịch rồi hỏng sẽ để lại một kế hoạch cụt mà
        // người dùng không hiểu vì sao thiếu ngày.
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = boQua == 0
            ? $"Đã tạo {daThem} buổi ôn từ nay tới ngày thi."
            : $"Đã tạo {daThem} buổi ôn ({boQua} buổi bị bỏ qua vì vượt giới hạn lời nhắc).";
        return RedirectToAction("Index");
    }

    private bool LaJson()
        => Request.Headers.Accept.Any(a => a != null && a.Contains("application/json", StringComparison.OrdinalIgnoreCase));
}
