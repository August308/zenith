using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Admin;
using Zenith.Application.Features.Exams;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) ĐỀ THI và CA THI phía giảng viên (Admin).
///
/// Vòng đời: ma trận đề → RÚT câu từ ngân hàng thành đề gốc (bản chụp) → trộn mã đề, in / xuất Word →
/// mở ca thi → theo dõi → kết quả và phân tích câu hỏi.
///
/// ━━ KHOÁ ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Từ lúc có NGƯỜI ĐẦU TIÊN bắt đầu làm bài, đề bị khoá: không đổi câu, không đổi cách trộn, không
/// giảm số mã đề. Mã đề được tính lại từ hạt giống mỗi lần chấm (ExamShuffler), nên đổi một trong ba
/// thứ đó sau khi đã có bài làm là đổi luôn "câu 7 mã 103 là câu nào" của những bài đã nộp.
/// TĂNG số mã đề thì vẫn được — các mã cũ giữ nguyên (luật ③ của ExamShuffler).
/// </summary>
[Route("admin/exams")]
public class AdminExamController : ExamAdminControllerBase
{
    private readonly IExamDocumentWriter _docx;

    public AdminExamController(ICurrentUserService currentUser, IUnitOfWork uow, IExamDocumentWriter docx) : base(currentUser, uow)
    {
        _docx = docx;
    }

    // ── ĐỀ THI ────────────────────────────────────────────────────────────────────────────────────

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var toi = Me;
        var de = (await Uow.ExamPapers.FindAsync(p => p.CourseId != null || p.OwnerId == toi, ct))
            .OrderByDescending(p => p.CreatedAt).ToList();
        var maDe = de.Select(p => p.Id).ToList();

        var cau = maDe.Count == 0 ? new List<ExamPaperItem>() : (await Uow.ExamPaperItems.FindAsync(i => maDe.Contains(i.ExamPaperId), ct)).ToList();
        var ca = maDe.Count == 0 ? new List<ExamSession>() : (await Uow.ExamSessions.FindAsync(s => maDe.Contains(s.ExamPaperId), ct)).ToList();
        var phamVi = await ScopesAsync(ct);

        return View("~/Views/AdminExam/Index.cshtml", new ExamIndexViewModel
        {
            Scopes = phamVi,
            Papers = de.Select(p => new ExamIndexViewModel.PaperRow(p, cau.Count(i => i.ExamPaperId == p.Id), ca.Count(s => s.ExamPaperId == p.Id), phamVi.FirstOrDefault(x => x.CourseId == p.CourseId)?.Label ?? "(khoá đã xoá)")).ToList()
        });
    }

    [HttpGet("new")]
    public async Task<IActionResult> New(Guid? courseId = null, CancellationToken ct = default)
    {
        var nhan = await ScopeLabelAsync(courseId, ct);
        if (nhan == null) return NotFound();

        return await TrangTaoDeAsync(new ExamNewViewModel { CourseId = courseId, ScopeLabel = nhan }, ct);
    }

    /// <summary>Dựng trang lập ma trận: điền phần đọc từ kho vào <paramref name="vm"/> (phần người dùng đã nhập thì giữ nguyên).</summary>
    private async Task<IActionResult> TrangTaoDeAsync(ExamNewViewModel vm, CancellationToken ct)
    {
        var kho = await LoadBankAsync(vm.CourseId, ct);
        var daDuyet = kho.Where(q => q.Status == BankQuestionStatus.Approved).ToList();
        vm.Scopes = await ScopesAsync(ct);
        vm.Topics = TopicsOf(daDuyet);
        vm.Availability = ExamBlueprint.Availability(ApprovedPool(kho));
        vm.ApprovedTotal = daDuyet.Count;
        return View("~/Views/AdminExam/New.cshtml", vm);
    }

    /// <summary>Đọc một số thực từ biểu mẫu theo văn hoá BẤT BIẾN (chấp nhận cả dấu phẩy thập phân). Hỏng thì trả <paramref name="macDinh"/>.</summary>
    private static double DocSoThuc(string? tho, double macDinh)
        => double.TryParse((tho ?? string.Empty).Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : macDinh;

    /// <summary>
    /// Tạo đề: đọc ma trận từ biểu mẫu, rút câu, chụp lại.
    /// Kho thiếu ở BẤT KỲ ô nào thì KHÔNG tạo đề: một đề thiếu câu so với ma trận mà vẫn được lưu
    /// sẽ được in ra trước khi ai đó đếm lại.
    ///
    /// 🔧 (2026-10-08, đợt 24 — soát lỗi) BA chỗ của bản đầu đã đổi:
    ///   • Ma trận: mỗi HÀNG gửi một trường <c>topics</c>, mỗi Ô gửi một trường tên <c>c_{hàng}_{mức}</c>.
    ///     Bản đầu gửi ba danh sách song song topics/levels/counts cho từng ô — một ô số để trống bị
    ///     bộ gắn kết bỏ qua là mọi ô phía sau lệch sang chủ đề khác; và 12 trường mỗi chủ đề chạm
    ///     trần 1024 trường của ASP.NET Core ở khoảng 85 chủ đề (đã nới bằng RequestFormLimits).
    ///   • Điểm mỗi câu nhận dạng CHUỖI rồi đọc bằng văn hoá bất biến. Nhận thẳng double thì trên
    ///     Windows tiếng Việt "0.25" được hiểu là 25 (dấu chấm là dấu nhóm nghìn).
    ///   • Bị từ chối thì dựng lại trang với đúng những gì đã nhập, không chuyển hướng về trang trống.
    /// </summary>
    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    [RequestFormLimits(ValueCountLimit = 8192)]
    public async Task<IActionResult> Create(Guid? courseId, string? title, string? subject, int durationMinutes, int versionCount,
        bool shuffleQuestions, bool shuffleOptions, List<string>? topics,
        string? pointsLevel1 = null, string? pointsLevel2 = null, string? pointsLevel3 = null, string? pointsLevel4 = null, CancellationToken ct = default)
    {
        var nhan = await ScopeLabelAsync(courseId, ct);
        if (nhan == null) return NotFound();

        var diemTheoMuc = new[] { DocSoThuc(pointsLevel1, 1), DocSoThuc(pointsLevel2, 1), DocSoThuc(pointsLevel3, 1), DocSoThuc(pointsLevel4, 1) };
        var dong = new List<ExamBlueprint.Row>();
        var daNhap = new Dictionary<string, int>(StringComparer.Ordinal);
        var soHang = Math.Min(topics?.Count ?? 0, ExamBlueprint.MaxRows * 10);
        for (var i = 0; i < soHang; i++)
        {
            var chuDe = topics![i] ?? string.Empty;
            for (var muc = BankRules.MinLevel; muc <= BankRules.MaxLevel; muc++)
            {
                // Ô bị khoá (kho không có câu) không được trình duyệt gửi lên ⇒ coi là 0.
                if (!int.TryParse(Request.Form[$"c_{i}_{muc}"].ToString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var soCau) || soCau <= 0) continue;
                dong.Add(new ExamBlueprint.Row(chuDe, muc, soCau, diemTheoMuc[muc - 1]));
                daNhap[ExamBlueprint.CellKey(chuDe, muc)] = soCau;
            }
        }

        var ten = (title ?? string.Empty).Trim();
        var nhapLai = new ExamNewViewModel
        {
            CourseId = courseId, ScopeLabel = nhan, Title = ten, Subject = subject, DurationMinutes = durationMinutes, VersionCount = versionCount,
            ShuffleQuestions = shuffleQuestions, ShuffleOptions = shuffleOptions, Counts = daNhap, Points = diemTheoMuc
        };

        var maTran = ExamBlueprint.Normalize(dong);
        var loi = ExamBlueprint.Validate(maTran, durationMinutes);
        if (ten.Length < 3) loi.Add("Tên đề cần ít nhất 3 ký tự.");
        if (ten.Length > 200) loi.Add("Tên đề dài tối đa 200 ký tự.");
        if (loi.Count > 0) { nhapLai.Error = string.Join(" ", loi); return await TrangTaoDeAsync(nhapLai, ct); }

        var kho = await LoadBankAsync(courseId, ct);
        var hatGiong = ExamShuffler.NewSeed();
        var rut = ExamBlueprint.Draw(maTran, ApprovedPool(kho), hatGiong);
        if (!rut.IsComplete)
        {
            nhapLai.Error = "Ngân hàng không đủ câu đã duyệt cho ma trận này: "
                + string.Join("; ", rut.Shortages.Select(t => $"“{t.Topic}” mức {BankRules.LevelLabel(t.Level)} cần {t.Wanted}, chỉ có {t.Available}"))
                + ". Giảm số câu ở các ô đó hoặc duyệt thêm câu hỏi.";
            return await TrangTaoDeAsync(nhapLai, ct);
        }

        var de = new ExamPaper
        {
            OwnerId = Me,
            CourseId = courseId,
            Title = ten,
            Subject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim()[..Math.Min(subject.Trim().Length, 200)],
            DurationMinutes = durationMinutes,
            BlueprintJson = ExamBlueprint.Serialize(maTran),
            Seed = hatGiong,
            VersionCount = ExamShuffler.ClampVersions(versionCount),
            ShuffleQuestions = shuffleQuestions,
            ShuffleOptions = shuffleOptions
        };
        await Uow.ExamPapers.AddAsync(de, ct);

        var theoMa = kho.ToDictionary(q => q.Id);
        var thuTu = 0;
        foreach (var p in rut.Picked)
            await Uow.ExamPaperItems.AddAsync(ExamPaperMap.Snapshot(theoMa[p.Id], de.Id, thuTu++, p.Points), ct);

        await Uow.ActivityLogs.LogAsync(Me, $"ExamCreate:{de.Id}:{rut.Picked.Count}", null, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã rút {rut.Picked.Count} câu theo ma trận và tạo {de.VersionCount} mã đề.";
        return RedirectToAction(nameof(Detail), new { id = de.Id });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        var de = await NapDeAsync(id, ct);
        if (de == null) return NotFound();
        var (paper, items) = de.Value;

        var ca = (await Uow.ExamSessions.FindAsync(s => s.ExamPaperId == id, ct)).OrderByDescending(s => s.OpensAt).ToList();
        var maCa = ca.Select(s => s.Id).ToList();
        var bai = maCa.Count == 0 ? new List<ExamSubmission>() : (await Uow.ExamSubmissions.FindAsync(b => maCa.Contains(b.ExamSessionId), ct)).ToList();
        var bayGio = DateTime.UtcNow;
        var maTran = ExamBlueprint.Parse(paper.BlueprintJson);

        return View("~/Views/AdminExam/Detail.cshtml", new ExamDetailViewModel
        {
            Paper = paper,
            ScopeLabel = await ScopeLabelAsync(paper.CourseId, ct) ?? "(khoá đã xoá)",
            Items = items,
            Blueprint = maTran,
            LevelShare = ExamBlueprint.LevelShare(maTran),
            VersionCodes = Enumerable.Range(0, ExamShuffler.ClampVersions(paper.VersionCount)).Select(ExamShuffler.CodeOf).ToList(),
            Sessions = ca.Select(s => new ExamDetailViewModel.SessionRow(s, ExamSessionRules.StateOf(s.OpensAt, s.ClosesAt, s.IsCancelled, bayGio), bai.Count(b => b.ExamSessionId == s.Id), bai.Count(b => b.ExamSessionId == s.Id && b.SubmittedAt != null))).ToList(),
            IsLocked = bai.Count > 0,
            Scopes = await ScopesAsync(ct),
            NowLocal = VietnamTime.FromUtc(bayGio)
        });
    }

    /// <summary>Sửa thông tin và cách trộn. Đề đã khoá thì chỉ nhận tên, môn và việc TĂNG số mã đề.</summary>
    [HttpPost("{id:guid}/settings")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(Guid id, string? title, string? subject, int durationMinutes, int versionCount,
        bool shuffleQuestions, bool shuffleOptions, CancellationToken ct)
    {
        var paper = await Uow.ExamPapers.GetByIdAsync(id, ct);
        if (paper == null || !CanEdit(paper.OwnerId, paper.CourseId)) return NotFound();

        var ten = (title ?? string.Empty).Trim();
        if (ten.Length < 3 || ten.Length > 200) { TempData["Error"] = "Tên đề phải từ 3 đến 200 ký tự."; return RedirectToAction(nameof(Detail), new { id }); }

        var daKhoa = await DaCoBaiLamAsync(id, ct);
        var soMa = ExamShuffler.ClampVersions(versionCount);

        paper.Title = ten;
        paper.Subject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim()[..Math.Min(subject.Trim().Length, 200)];

        if (daKhoa)
        {
            paper.VersionCount = Math.Max(paper.VersionCount, soMa);
            TempData["Success"] = "Đã lưu. Đề đã có người làm bài nên chỉ đổi được tên, môn và tăng số mã đề.";
        }
        else
        {
            if (durationMinutes >= ExamBlueprint.MinDurationMinutes && durationMinutes <= ExamBlueprint.MaxDurationMinutes)
                paper.DurationMinutes = durationMinutes;
            paper.VersionCount = soMa;
            paper.ShuffleQuestions = shuffleQuestions;
            paper.ShuffleOptions = shuffleOptions;
            TempData["Success"] = "Đã lưu cài đặt đề.";
        }

        paper.UpdatedAt = DateTime.UtcNow;
        await Uow.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Detail), new { id });
    }

    /// <summary>
    /// Đổi MỘT câu trong đề bằng một câu khác cùng ô (chủ đề + mức độ) chưa có trong đề — dùng khi đọc
    /// lại đề thấy một câu không ưng. Chỉ khi đề chưa khoá.
    /// </summary>
    [HttpPost("{id:guid}/swap/{itemId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Swap(Guid id, Guid itemId, CancellationToken ct)
    {
        var de = await NapDeAsync(id, ct);
        if (de == null) return NotFound();
        var (paper, items) = de.Value;
        if (!CanEdit(paper.OwnerId, paper.CourseId)) return NotFound();

        var cu = items.FirstOrDefault(i => i.Id == itemId);
        if (cu == null) return NotFound();
        if (await DaCoBaiLamAsync(id, ct)) { TempData["Error"] = "Đề đã có người làm bài nên không đổi câu được nữa."; return RedirectToAction(nameof(Detail), new { id }); }

        var kho = await LoadBankAsync(paper.CourseId, ct);
        var dangDung = items.Where(i => i.BankQuestionId.HasValue).Select(i => i.BankQuestionId!.Value).ToHashSet();
        var mot = new List<ExamBlueprint.Row> { new(cu.Topic, cu.Level, 1, cu.Points) };

        // Hạt giống con lấy theo số lần đề đã được sửa (UpdatedAt) để bấm "đổi" lần hai ra câu khác.
        var rut = ExamBlueprint.Draw(mot, ApprovedPool(kho), paper.Seed ^ paper.UpdatedAt.Ticks, dangDung);
        if (rut.Picked.Count == 0)
        {
            TempData["Error"] = $"Ngân hàng không còn câu đã duyệt nào khác ở “{cu.Topic}” mức {BankRules.LevelLabel(cu.Level)}.";
            return RedirectToAction(nameof(Detail), new { id });
        }

        var moi = kho.First(q => q.Id == rut.Picked[0].Id);
        var theoDoi = await Uow.ExamPaperItems.GetByIdAsync(cu.Id, ct);
        if (theoDoi == null) return NotFound();

        // Ghi đè lên CHÍNH dòng cũ (giữ Id và OrderIndex) thay vì xoá–thêm: vị trí của câu trong đề
        // gốc không đổi nên thứ tự các câu khác trong mọi mã đề cũng không đổi.
        theoDoi.BankQuestionId = moi.Id;
        theoDoi.Topic = moi.Topic;
        theoDoi.Level = moi.Level;
        theoDoi.Type = moi.Type;
        theoDoi.Content = moi.Content;
        theoDoi.OptionsJson = moi.OptionsJson;
        theoDoi.CorrectAnswer = moi.CorrectAnswer;
        theoDoi.Explanation = moi.Explanation;
        theoDoi.FixedOptionOrder = moi.FixedOptionOrder;
        theoDoi.UpdatedAt = DateTime.UtcNow;

        var theoDoiDe = await Uow.ExamPapers.GetByIdAsync(id, ct);
        if (theoDoiDe != null) theoDoiDe.UpdatedAt = DateTime.UtcNow;

        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = "Đã đổi câu hỏi.";
        return Redirect("/admin/exams/" + id + "#cau-" + (cu.OrderIndex + 1));
    }

    [HttpPost("{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var paper = await Uow.ExamPapers.GetByIdAsync(id, ct);
        if (paper == null || !CanEdit(paper.OwnerId, paper.CourseId)) return NotFound();

        // Khoá ngoại ExamSessions → ExamPapers là CHẶN xoá; kiểm trước để báo bằng lời thay vì để
        // SQL Server ném lỗi ràng buộc.
        if (await Uow.ExamSessions.AnyAsync(s => s.ExamPaperId == id, ct))
        {
            TempData["Error"] = "Đề này đã có ca thi nên không xoá được (bài làm và kết quả phân tích đang dựa vào nó).";
            return RedirectToAction(nameof(Detail), new { id });
        }

        await Uow.ExamPapers.DeleteAsync(paper, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = "Đã xoá đề.";
        return RedirectToAction(nameof(Index));
    }

    // ── IN VÀ XUẤT ────────────────────────────────────────────────────────────────────────────────

    /// <summary>Trang in: <c>v</c> = số thứ tự mã đề, bỏ trống = mọi mã. <c>key</c> = kèm bảng đáp án.</summary>
    [HttpGet("{id:guid}/print")]
    public async Task<IActionResult> Print(Guid id, int? v = null, bool key = false, CancellationToken ct = default)
    {
        var de = await NapDeAsync(id, ct);
        if (de == null) return NotFound();
        var (paper, items) = de.Value;

        var tatCa = DungMaDe(paper, items);
        var chon = v is int so && so >= 0 && so < tatCa.Count ? new List<ExamPrintModel.PrintPaper> { tatCa[so] } : tatCa;

        return View("~/Views/AdminExam/Print.cshtml", new ExamPrintViewModel
        {
            PaperId = id,
            Papers = chon,
            Key = ExamPrintModel.KeyTable(chon),
            ShowKey = key
        });
    }

    [HttpGet("{id:guid}/docx")]
    public async Task<IActionResult> Docx(Guid id, bool key = true, CancellationToken ct = default)
    {
        var de = await NapDeAsync(id, ct);
        if (de == null) return NotFound();
        var (paper, items) = de.Value;
        if (items.Count == 0) return NotFound();

        var tep = _docx.WritePapers(DungMaDe(paper, items), key);
        var ten = "de-thi-" + VietnamTime.FromUtc(paper.CreatedAt).ToString("yyyyMMdd") + "-" + paper.Id.ToString("N")[..6] + ".docx";
        return File(tep, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", ten);
    }

    // ── CA THI ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Mở một ca thi trên đề. Giờ mở / đóng nhập theo GIỜ VIỆT NAM (ô datetime-local), lưu UTC.</summary>
    [HttpPost("{id:guid}/sessions/create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSession(Guid id, string? title, DateTime? opensAtLocal, DateTime? closesAtLocal,
        int durationMinutes, Guid? sessionCourseId, bool showResultImmediately, CancellationToken ct)
    {
        var de = await NapDeAsync(id, ct);
        if (de == null) return NotFound();
        var (paper, items) = de.Value;
        if (!CanEdit(paper.OwnerId, paper.CourseId)) return NotFound();

        if (items.Count == 0) { TempData["Error"] = "Đề chưa có câu hỏi nào."; return RedirectToAction(nameof(Detail), new { id }); }
        if (opensAtLocal == null || closesAtLocal == null) { TempData["Error"] = "Cần nhập cả giờ mở và giờ đóng."; return RedirectToAction(nameof(Detail), new { id }); }

        var mo = VietnamTime.ToUtc(opensAtLocal.Value);
        var dong = VietnamTime.ToUtc(closesAtLocal.Value);
        var loi = ExamSessionRules.Validate(title, mo, dong, durationMinutes);
        if (dong <= DateTime.UtcNow) loi.Add("Giờ đóng đã qua.");
        if (sessionCourseId is Guid maKhoa && await Uow.Courses.GetByIdAsync(maKhoa, ct) == null) loi.Add("Khoá học không tồn tại.");
        if (loi.Count > 0) { TempData["Error"] = string.Join(" ", loi); return RedirectToAction(nameof(Detail), new { id }); }

        // Mã vào thi: sinh ngẫu nhiên thật (không cần tái lập) và thử lại nếu trùng một ca CÒN HIỆU LỰC.
        var maDangDung = (await Uow.ExamSessions.FindAsync(s => !s.IsCancelled && s.ClosesAt > DateTime.UtcNow, ct)).Select(s => s.AccessCode).ToHashSet(StringComparer.Ordinal);
        // Hạt giống lấy từ bộ sinh số MẬT MÃ: mã vào thi là thứ duy nhất chắn giữa một đường dẫn và đề thi,
        // không được suy ra được từ Random.Shared.
        var boSinh = new SeededRandom(BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)));
        var ma = ExamSessionRules.GenerateCode(boSinh);
        for (var lan = 0; lan < 20 && maDangDung.Contains(ma); lan++) ma = ExamSessionRules.GenerateCode(boSinh);

        var ca = new ExamSession
        {
            ExamPaperId = id,
            CourseId = sessionCourseId,
            Title = title!.Trim(),
            AccessCode = ma,
            OpensAt = mo,
            ClosesAt = dong,
            DurationMinutes = durationMinutes,
            ShowResultImmediately = showResultImmediately,
            CreatedByUserId = Me
        };
        await Uow.ExamSessions.AddAsync(ca, ct);
        await Uow.ActivityLogs.LogAsync(Me, $"ExamSessionCreate:{ca.Id}", null, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã tạo ca thi. Mã vào thi: {ma}";
        return RedirectToAction(nameof(Monitor), new { sid = ca.Id });
    }

    [HttpGet("session/{sid:guid}")]
    public async Task<IActionResult> Monitor(Guid sid, CancellationToken ct)
    {
        var nap = await NapCaAsync(sid, ct);
        if (nap == null) return NotFound();
        var (ca, paper, items) = nap.Value;

        var bai = await ChotBaiQuaHanAsync(ca, items, ct);
        var maNguoi = bai.Select(b => b.UserId).Distinct().ToList();
        var nguoi = maNguoi.Count == 0 ? new Dictionary<Guid, Zenith.Domain.Entities.User>() : (await Uow.Users.FindAsync(u => maNguoi.Contains(u.Id), ct)).ToDictionary(u => u.Id);
        var bayGio = DateTime.UtcNow;
        var khoa = ca.CourseId is Guid mk ? await Uow.Courses.GetByIdAsync(mk, ct) : null;

        return View("~/Views/AdminExam/Session.cshtml", new ExamSessionViewModel
        {
            Session = ca,
            Paper = paper,
            State = ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, bayGio),
            CourseTitle = khoa?.Title,
            QuestionCount = items.Count,
            Rows = bai.OrderBy(b => b.StartedAt).Select(b => new ExamSessionViewModel.SubmissionRow(b, nguoi.TryGetValue(b.UserId, out var u) ? u.FullName : "(tài khoản đã xoá)", nguoi.TryGetValue(b.UserId, out var u2) ? u2.Email : "", ExamShuffler.CodeOf(b.VersionNo))).ToList()
        });
    }

    /// <summary>Trạng thái gọn cho màn theo dõi hỏi lại mỗi vài giây — xem initSessionMonitor trong exam.js.</summary>
    [HttpGet("session/{sid:guid}/state")]
    public async Task<IActionResult> SessionState(Guid sid, CancellationToken ct)
    {
        var ca = await Uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return NotFound();
        // Cùng phép kiểm phạm vi với mọi action khác của ca thi (đề riêng của người khác thì 404).
        var de = await Uow.ExamPapers.GetByIdAsync(ca.ExamPaperId, ct);
        if (de == null || !(de.CourseId.HasValue || de.OwnerId == Me)) return NotFound();
        var bai = await Uow.ExamSubmissions.FindAsync(b => b.ExamSessionId == sid, ct);
        var trangThai = ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, DateTime.UtcNow);
        return Json(new
        {
            state = trangThai.ToString(),
            started = bai.Count,
            submitted = bai.Count(b => b.SubmittedAt != null)
        });
    }

    /// <summary>Đóng ngay · huỷ · gia hạn thêm N phút. Một action cho ba nút vì cả ba chỉ sửa hai cột của ca thi.</summary>
    [HttpPost("session/{sid:guid}/control")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Control(Guid sid, string? act, int minutes = 0, CancellationToken ct = default)
    {
        var ca = await Uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return NotFound();
        var paper = await Uow.ExamPapers.GetByIdAsync(ca.ExamPaperId, ct);
        if (paper == null || !CanEdit(paper.OwnerId, paper.CourseId)) return NotFound();

        var bayGio = DateTime.UtcNow;
        switch (act)
        {
            case "close":
                if (ca.ClosesAt > bayGio) ca.ClosesAt = bayGio;
                // Ca chưa mở mà bị đóng: kéo luôn giờ mở về hiện tại để không thành "đóng trước khi mở".
                if (ca.OpensAt > bayGio) ca.OpensAt = bayGio;
                TempData["Success"] = "Đã đóng ca thi. Các bài đang làm dở được chốt từ bản lưu tự động.";
                break;

            case "cancel":
                ca.IsCancelled = true;
                TempData["Success"] = "Đã huỷ ca thi. Bài đang làm dở bị chốt lại; người thi không xem được đáp án của ca đã huỷ.";
                break;

            case "extend":
            {
                // 🔧 (đợt 24 — soát lỗi) Bản đầu gia hạn được cả ca ĐÃ HUỶ (và lặng lẽ bỏ cờ huỷ) lẫn ca đã
                // đóng mà người nộp rồi đã xem đáp án — tức là mở lại một đề kèm đáp án. Xem ExamSessionRules.CanExtend.
                var trangThai = ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, bayGio);
                var daCoNguoiNop = await Uow.ExamSubmissions.AnyAsync(b => b.ExamSessionId == sid && b.SubmittedAt != null, ct);
                if (!ExamSessionRules.CanExtend(trangThai, ca.ShowResultImmediately, daCoNguoiNop))
                {
                    TempData["Error"] = trangThai == ExamSessionRules.SessionState.Cancelled
                        ? "Ca thi đã huỷ thì không gia hạn được. Hãy mở một ca mới từ trang đề."
                        : "Ca thi đã đóng và đã có người nộp bài — họ xem được đáp án rồi, nên không mở lại được. Hãy mở một ca mới (nên dùng đề khác).";
                    return RedirectToAction(nameof(Monitor), new { sid });
                }

                var them = Math.Clamp(minutes, 1, 120);
                // Gia hạn một ca ĐÃ đóng tính từ bây giờ, không từ giờ đóng cũ — nếu không, "thêm 10
                // phút" cho một ca đóng từ 20 phút trước vẫn là một ca đã đóng.
                var dongMoi = (ca.ClosesAt > bayGio ? ca.ClosesAt : bayGio).AddMinutes(them);
                if ((dongMoi - ca.OpensAt).TotalHours > ExamSessionRules.MaxWindowHours)
                {
                    TempData["Error"] = $"Một ca thi kéo dài tối đa {ExamSessionRules.MaxWindowHours / 24} ngày.";
                    return RedirectToAction(nameof(Monitor), new { sid });
                }
                ca.ClosesAt = dongMoi;
                TempData["Success"] = $"Đã gia hạn thêm {them} phút. Người đang làm chỉ được hưởng nếu còn trong thời lượng làm bài của riêng họ.";
                break;
            }

            default:
                TempData["Error"] = "Thao tác không hợp lệ.";
                return RedirectToAction(nameof(Monitor), new { sid });
        }

        ca.UpdatedAt = bayGio;
        await Uow.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Monitor), new { sid });
    }

    [HttpGet("session/{sid:guid}/csv")]
    public async Task<IActionResult> Csv(Guid sid, CancellationToken ct)
    {
        var nap = await NapCaAsync(sid, ct);
        if (nap == null) return NotFound();
        var (ca, _, items) = nap.Value;

        var bai = await ChotBaiQuaHanAsync(ca, items, ct);
        var maNguoi = bai.Select(b => b.UserId).Distinct().ToList();
        var nguoi = maNguoi.Count == 0 ? new Dictionary<Guid, Zenith.Domain.Entities.User>() : (await Uow.Users.FindAsync(u => maNguoi.Contains(u.Id), ct)).ToDictionary(u => u.Id);

        var csv = CsvBuilder.Build(
            new[] { "Họ tên", "Email", "Mã đề", "Bắt đầu", "Nộp lúc", "Số câu đúng", "Tổng số câu", "Điểm (thang 10)", "Ghi chú" },
            bai.OrderBy(b => nguoi.TryGetValue(b.UserId, out var u) ? u.FullName : "").Select(b => (IEnumerable<string?>)new[]
            {
                nguoi.TryGetValue(b.UserId, out var u1) ? u1.FullName : "(tài khoản đã xoá)",
                nguoi.TryGetValue(b.UserId, out var u2) ? u2.Email : "",
                ExamShuffler.CodeOf(b.VersionNo),
                VietnamTime.FromUtc(b.StartedAt).ToString("dd/MM/yyyy HH:mm:ss"),
                b.SubmittedAt is DateTime nop ? VietnamTime.FromUtc(nop).ToString("dd/MM/yyyy HH:mm:ss") : "đang làm",
                b.SubmittedAt != null ? b.CorrectCount.ToString() : "",
                b.TotalCount.ToString(),
                b.SubmittedAt != null ? b.Score.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "",
                b.AutoSubmitted ? "Máy chủ tự chốt (hết giờ)" : ""
            }));

        return File(CsvBuilder.ToFileBytes(csv), "text/csv; charset=utf-8", $"ket-qua-ca-thi-{VietnamTime.FromUtc(ca.OpensAt):yyyyMMdd-HHmm}.csv");
    }

    [HttpGet("session/{sid:guid}/analysis")]
    public async Task<IActionResult> Analysis(Guid sid, CancellationToken ct)
    {
        var nap = await NapCaAsync(sid, ct);
        if (nap == null) return NotFound();
        var (ca, paper, items) = nap.Value;

        var bai = (await ChotBaiQuaHanAsync(ca, items, ct)).Where(b => b.SubmittedAt != null).ToList();
        var khoaCham = ExamPaperMap.GradingKey(items);

        // Chấm LẠI từ AnswersJson thay vì đọc cột Score: phân tích cần câu trả lời từng câu, và chấm lại
        // bằng đúng hàm đã chấm lúc nộp thì hai con số không thể lệch nhau.
        var phieu = bai.Select(b => ExamPaperMap.ToSheet(ExamGrading.Grade(khoaCham, ExamGrading.ParseAnswers(b.AnswersJson)))).ToList();
        var baoCao = ItemAnalysis.Analyze(ExamPaperMap.AnalysisKey(items), phieu);

        var maNganHang = items.Where(i => i.BankQuestionId.HasValue).Select(i => i.BankQuestionId!.Value).Distinct().ToList();
        var daNgung = maNganHang.Count == 0
            ? new HashSet<Guid>()
            : (await Uow.BankQuestions.FindAsync(q => maNganHang.Contains(q.Id) && q.Status == BankQuestionStatus.Retired, ct)).Select(q => q.Id).ToHashSet();

        return View("~/Views/AdminExam/Analysis.cshtml", new ExamAnalysisViewModel
        {
            Session = ca,
            Paper = paper,
            Report = baoCao,
            Items = items,
            RetiredBankIds = daNgung
        });
    }

    /// <summary>Từ trang phân tích: ngừng dùng câu ngân hàng đứng sau một câu của đề (câu bị gắn cờ "có vấn đề").</summary>
    [HttpPost("session/{sid:guid}/retire/{itemId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Retire(Guid sid, Guid itemId, CancellationToken ct)
    {
        var item = await Uow.ExamPaperItems.GetByIdAsync(itemId, ct);
        var ca = await Uow.ExamSessions.GetByIdAsync(sid, ct);
        if (item == null || ca == null || item.ExamPaperId != ca.ExamPaperId || item.BankQuestionId is not Guid maCau) return NotFound();

        var cau = await Uow.BankQuestions.GetByIdAsync(maCau, ct);
        if (cau == null) { TempData["Error"] = "Câu hỏi gốc không còn trong ngân hàng."; return RedirectToAction(nameof(Analysis), new { sid }); }
        if (!CanEdit(cau.OwnerId, cau.CourseId)) return NotFound();

        cau.Status = BankQuestionStatus.Retired;
        cau.UpdatedAt = DateTime.UtcNow;
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = "Đã ngừng dùng câu hỏi này trong ngân hàng — nó sẽ không được rút vào đề mới. Đề và kết quả hiện tại không đổi.";
        return RedirectToAction(nameof(Analysis), new { sid });
    }

    // ── phần dùng chung ───────────────────────────────────────────────────────────────────────────

    private async Task<(ExamPaper Paper, List<ExamPaperItem> Items)?> NapDeAsync(Guid id, CancellationToken ct)
    {
        var paper = await Uow.ExamPapers.GetByIdAsync(id, ct);
        if (paper == null || !(paper.CourseId.HasValue || paper.OwnerId == Me)) return null;
        var items = ExamPaperMap.Ordered(await Uow.ExamPaperItems.FindAsync(i => i.ExamPaperId == id, ct));
        return (paper, items);
    }

    private async Task<(ExamSession Session, ExamPaper Paper, List<ExamPaperItem> Items)?> NapCaAsync(Guid sid, CancellationToken ct)
    {
        var ca = await Uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return null;
        var de = await NapDeAsync(ca.ExamPaperId, ct);
        if (de == null) return null;
        return (ca, de.Value.Paper, de.Value.Items);
    }

    private async Task<bool> DaCoBaiLamAsync(Guid paperId, CancellationToken ct)
    {
        var maCa = (await Uow.ExamSessions.FindAsync(s => s.ExamPaperId == paperId, ct)).Select(s => s.Id).ToList();
        return maCa.Count > 0 && await Uow.ExamSubmissions.AnyAsync(b => maCa.Contains(b.ExamSessionId), ct);
    }

    private static List<ExamPrintModel.PrintPaper> DungMaDe(ExamPaper paper, List<ExamPaperItem> items)
        => ExamPaperMap.Versions(paper, items).Select(v => ExamPrintModel.Build(paper, items, v)).ToList();

    /// <summary>
    /// Nạp mọi bài làm của ca và CHỐT những bài đã quá hạn mà chưa nộp (ExamSessionRules.NeedsFinalize):
    /// chấm từ bản lưu tự động, đánh dấu AutoSubmitted. Gọi ở mọi màn đọc kết quả, để điểm và phân
    /// tích không bao giờ thiếu người "đang làm" mãi mãi vì họ đóng trình duyệt.
    /// </summary>
    private async Task<List<ExamSubmission>> ChotBaiQuaHanAsync(ExamSession ca, List<ExamPaperItem> items, CancellationToken ct)
    {
        var bai = (await Uow.ExamSubmissions.FindAsync(b => b.ExamSessionId == ca.Id, ct)).ToList();
        var bayGio = DateTime.UtcNow;
        var khoaCham = ExamPaperMap.GradingKey(items);
        var coDoi = false;

        for (var i = 0; i < bai.Count; i++)
        {
            var b = bai[i];
            if (b.SubmittedAt != null) continue;
            var han = ExamSessionRules.DeadlineOf(b.StartedAt, ca.DurationMinutes, ca.ClosesAt);
            // Ca bị huỷ thì chốt ngay mọi bài đang dở, không chờ tới hạn của từng người.
            if (!ca.IsCancelled && !ExamSessionRules.NeedsFinalize(b.SubmittedAt, han, bayGio)) continue;

            var theoDoi = await Uow.ExamSubmissions.GetByIdAsync(b.Id, ct);
            if (theoDoi == null) continue;
            bai[i] = theoDoi;   // dù chốt ở đây hay đã được chốt ở nơi khác, danh sách trả về phải mang bản mới
            if (theoDoi.SubmittedAt != null) continue;

            var kq = ExamGrading.Grade(khoaCham, ExamGrading.ParseAnswers(theoDoi.AnswersJson));
            theoDoi.Score = kq.Score;
            theoDoi.CorrectCount = kq.Correct;
            theoDoi.TotalCount = kq.Total;
            theoDoi.SubmittedAt = bayGio < han ? bayGio : han;   // ghi HẠN NỘP (hoặc lúc huỷ), không ghi "lúc có người mở trang này"
            theoDoi.AutoSubmitted = true;
            theoDoi.UpdatedAt = bayGio;
            coDoi = true;
        }

        // Một bài vừa được chính người thi nộp trong lúc vòng lặp trên chạy ⇒ dấu phiên bản dòng lệch,
        // lượt ghi này bị từ chối. Không sao: bỏ thay đổi của mình, đọc lại — bài kia đã chốt đúng; những
        // bài còn lại sẽ được chốt ở lần mở trang kế tiếp.
        if (coDoi && !await Uow.TrySaveChangesAsync(ct))
        {
            Uow.ClearTracking();
            bai = (await Uow.ExamSubmissions.FindAsync(x => x.ExamSessionId == ca.Id, ct)).ToList();
        }
        return bai;
    }
}
