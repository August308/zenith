using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Exams;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) ĐỀ THI và CA THI phía giảng viên (Admin).
///
/// 🔧 (2026-11-23, đợt 43) Toàn bộ nghiệp vụ (rút câu theo ma trận, khoá đề, đổi câu, mở ca, gia hạn, chốt bài quá hạn,
/// phân tích câu hỏi…) dời xuống ExamAdminService. Ở đây chỉ còn việc của tầng web: đọc biểu mẫu (kể cả các ô
/// c_{hàng}_{mức} của ma trận và số thực theo văn hoá bất biến), gọi service, chọn view / chuyển hướng / thông báo.
/// Các view nhận DTO (ExamPaperInfo, ExamSessionAdminInfo…) thay cho entity.
/// </summary>
[Route("admin/exams")]
public class AdminExamController : ExamAdminControllerBase
{
    private readonly ExamAdminService _exams;

    public AdminExamController(ICurrentUserService currentUser, IUnitOfWork uow, ExamBankScope bankScope, ExamAdminService exams)
        : base(currentUser, uow, bankScope)
    {
        _exams = exams;
    }

    /// <summary>Kết quả thất bại của service → 404 (không có / không được xem) hoặc thông báo lỗi rồi về <paramref name="veDau"/>.</summary>
    private IActionResult LoiHoac404<T>(Zenith.Application.Common.Result<T> kq, Func<IActionResult> veDau)
    {
        if (kq.StatusCode == 404) return NotFound();
        TempData["Error"] = kq.Message;
        return veDau();
    }

    // ── ĐỀ THI ─────────────────────────────────────────────────────────────────────────────────────────────

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
        => View("~/Views/AdminExam/Index.cshtml", await _exams.GetIndexAsync(Me, ct));

    [HttpGet("new")]
    public async Task<IActionResult> New(Guid? courseId = null, CancellationToken ct = default)
    {
        var nhan = await ScopeLabelAsync(courseId, ct);
        if (nhan == null) return NotFound();
        return await TrangTaoDeAsync(new ExamNewViewModel { CourseId = courseId, ScopeLabel = nhan }, ct);
    }

    /// <summary>Dựng trang lập ma trận: phần đọc từ kho lấy từ service, phần người dùng đã nhập trong <paramref name="vm"/> giữ nguyên.</summary>
    private async Task<IActionResult> TrangTaoDeAsync(ExamNewViewModel vm, CancellationToken ct)
    {
        var duLieu = await _exams.GetNewFormDataAsync(Me, vm.CourseId, ct);
        vm.Scopes = duLieu.Scopes;
        vm.Topics = duLieu.Topics;
        vm.Availability = duLieu.Availability;
        vm.ApprovedTotal = duLieu.ApprovedTotal;
        return View("~/Views/AdminExam/New.cshtml", vm);
    }

    /// <summary>
    /// Đọc một số thực từ biểu mẫu theo văn hoá BẤT BIẾN (chấp nhận cả dấu phẩy thập phân). Hỏng thì trả <paramref name="macDinh"/>.
    /// Nhận thẳng double thì trên Windows tiếng Việt "0.25" được hiểu là 25 (dấu chấm là dấu nhóm nghìn).
    /// </summary>
    private static double DocSoThuc(string? tho, double macDinh)
        => double.TryParse((tho ?? string.Empty).Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
               System.Globalization.CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : macDinh;

    /// <summary>
    /// Tạo đề. Ma trận đến theo hàng: mỗi HÀNG một trường <c>topics</c>, mỗi Ô một trường <c>c_{hàng}_{mức}</c> (đợt 24 —
    /// bản đầu gửi ba danh sách song song nên một ô trống làm mọi ô phía sau lệch chủ đề). Bị từ chối thì dựng lại trang
    /// với đúng những gì đã nhập, không chuyển hướng về trang trống.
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
                if (!int.TryParse(Request.Form[$"c_{i}_{muc}"].ToString(), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out var soCau) || soCau <= 0) continue;
                dong.Add(new ExamBlueprint.Row(chuDe, muc, soCau, diemTheoMuc[muc - 1]));
                daNhap[ExamBlueprint.CellKey(chuDe, muc)] = soCau;
            }
        }

        var kq = await _exams.CreateAsync(Me, new ExamCreateInput(courseId, title, subject, durationMinutes, versionCount,
            shuffleQuestions, shuffleOptions, dong), ct);
        if (!kq.IsSuccess)
        {
            return await TrangTaoDeAsync(new ExamNewViewModel
            {
                CourseId = courseId, ScopeLabel = nhan, Title = (title ?? string.Empty).Trim(), Subject = subject,
                DurationMinutes = durationMinutes, VersionCount = versionCount, ShuffleQuestions = shuffleQuestions,
                ShuffleOptions = shuffleOptions, Counts = daNhap, Points = diemTheoMuc, Error = kq.Message
            }, ct);
        }
        TempData["Success"] = kq.Data.Message;
        return RedirectToAction(nameof(Detail), new { id = kq.Data.PaperId });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        var kq = await _exams.GetDetailAsync(Me, id, ct);
        return kq.IsSuccess ? View("~/Views/AdminExam/Detail.cshtml", kq.Data) : NotFound();
    }

    /// <summary>Sửa thông tin và cách trộn. Đề đã khoá thì chỉ nhận tên, môn và việc TĂNG số mã đề.</summary>
    [HttpPost("{id:guid}/settings")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(Guid id, string? title, string? subject, int durationMinutes, int versionCount,
        bool shuffleQuestions, bool shuffleOptions, CancellationToken ct)
    {
        var kq = await _exams.UpdateSettingsAsync(Me, id, new ExamSettingsInput(title, subject, durationMinutes, versionCount, shuffleQuestions, shuffleOptions), ct);
        if (!kq.IsSuccess) return LoiHoac404(kq, () => RedirectToAction(nameof(Detail), new { id }));
        TempData["Success"] = kq.Data;
        return RedirectToAction(nameof(Detail), new { id });
    }

    /// <summary>Đổi MỘT câu trong đề bằng một câu khác cùng ô chưa có trong đề. Chỉ khi đề chưa khoá.</summary>
    [HttpPost("{id:guid}/swap/{itemId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Swap(Guid id, Guid itemId, CancellationToken ct)
    {
        var kq = await _exams.SwapAsync(Me, id, itemId, ct);
        if (!kq.IsSuccess) return LoiHoac404(kq, () => RedirectToAction(nameof(Detail), new { id }));
        TempData["Success"] = "Đã đổi câu hỏi.";
        return Redirect("/admin/exams/" + id + "#cau-" + (kq.Data + 1));
    }

    [HttpPost("{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var kq = await _exams.DeleteAsync(Me, id, ct);
        if (!kq.IsSuccess) return LoiHoac404(kq, () => RedirectToAction(nameof(Detail), new { id }));
        TempData["Success"] = "Đã xoá đề.";
        return RedirectToAction(nameof(Index));
    }

    // ── IN VÀ XUẤT ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Trang in: <c>v</c> = số thứ tự mã đề, bỏ trống = mọi mã. <c>key</c> = kèm bảng đáp án.</summary>
    [HttpGet("{id:guid}/print")]
    public async Task<IActionResult> Print(Guid id, int? v = null, bool key = false, CancellationToken ct = default)
    {
        var kq = await _exams.GetPrintAsync(Me, id, v, ct);
        if (!kq.IsSuccess || kq.Data == null) return NotFound();
        return View("~/Views/AdminExam/Print.cshtml", new ExamPrintViewModel
        {
            PaperId = kq.Data.PaperId, Papers = kq.Data.Papers, Key = kq.Data.Key, ShowKey = key
        });
    }

    [HttpGet("{id:guid}/docx")]
    public async Task<IActionResult> Docx(Guid id, bool key = true, CancellationToken ct = default)
    {
        var kq = await _exams.GetDocxAsync(Me, id, key, ct);
        return kq.IsSuccess && kq.Data != null ? File(kq.Data.Bytes, kq.Data.ContentType, kq.Data.FileName) : NotFound();
    }

    // ── CA THI ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Mở một ca thi trên đề. Giờ mở / đóng nhập theo GIỜ VIỆT NAM (ô datetime-local), lưu UTC.</summary>
    [HttpPost("{id:guid}/sessions/create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSession(Guid id, string? title, DateTime? opensAtLocal, DateTime? closesAtLocal,
        int durationMinutes, Guid? sessionCourseId, bool showResultImmediately, CancellationToken ct)
    {
        var kq = await _exams.CreateSessionAsync(Me, id,
            new ExamSessionInput(title, opensAtLocal, closesAtLocal, durationMinutes, sessionCourseId, showResultImmediately), ct);
        if (!kq.IsSuccess) return LoiHoac404(kq, () => RedirectToAction(nameof(Detail), new { id }));
        TempData["Success"] = $"Đã tạo ca thi. Mã vào thi: {kq.Data.AccessCode}";
        return RedirectToAction(nameof(Monitor), new { sid = kq.Data.SessionId });
    }

    [HttpGet("session/{sid:guid}")]
    public async Task<IActionResult> Monitor(Guid sid, CancellationToken ct)
    {
        var kq = await _exams.GetMonitorAsync(Me, sid, ct);
        return kq.IsSuccess ? View("~/Views/AdminExam/Session.cshtml", kq.Data) : NotFound();
    }

    /// <summary>Trạng thái gọn cho màn theo dõi hỏi lại mỗi vài giây — xem initSessionMonitor trong exam.js.</summary>
    [HttpGet("session/{sid:guid}/state")]
    public async Task<IActionResult> SessionState(Guid sid, CancellationToken ct)
    {
        var kq = await _exams.GetStateAsync(Me, sid, ct);
        if (!kq.IsSuccess || kq.Data == null) return NotFound();
        return Json(new { state = kq.Data.State, started = kq.Data.Started, submitted = kq.Data.Submitted });
    }

    /// <summary>Đóng ngay · huỷ · gia hạn thêm N phút.</summary>
    [HttpPost("session/{sid:guid}/control")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Control(Guid sid, string? act, int minutes = 0, CancellationToken ct = default)
    {
        var kq = await _exams.ControlAsync(Me, sid, act, minutes, ct);
        if (!kq.IsSuccess) return LoiHoac404(kq, () => RedirectToAction(nameof(Monitor), new { sid }));
        TempData["Success"] = kq.Data;
        return RedirectToAction(nameof(Monitor), new { sid });
    }

    [HttpGet("session/{sid:guid}/csv")]
    public async Task<IActionResult> Csv(Guid sid, CancellationToken ct)
    {
        var kq = await _exams.GetCsvAsync(Me, sid, ct);
        return kq.IsSuccess && kq.Data != null ? File(kq.Data.Bytes, kq.Data.ContentType, kq.Data.FileName) : NotFound();
    }

    [HttpGet("session/{sid:guid}/analysis")]
    public async Task<IActionResult> Analysis(Guid sid, CancellationToken ct)
    {
        var kq = await _exams.GetAnalysisAsync(Me, sid, ct);
        return kq.IsSuccess ? View("~/Views/AdminExam/Analysis.cshtml", kq.Data) : NotFound();
    }

    /// <summary>Từ trang phân tích: ngừng dùng câu ngân hàng đứng sau một câu của đề (câu bị gắn cờ "có vấn đề").</summary>
    [HttpPost("session/{sid:guid}/retire/{itemId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Retire(Guid sid, Guid itemId, CancellationToken ct)
    {
        var kq = await _exams.RetireAsync(Me, sid, itemId, ct);
        if (!kq.IsSuccess) return LoiHoac404(kq, () => RedirectToAction(nameof(Analysis), new { sid }));
        TempData["Success"] = kq.Data;
        return RedirectToAction(nameof(Analysis), new { sid });
    }
}
