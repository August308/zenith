using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Practice.Commands;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🔧 (2026-08-25) Trước đây Index() tự dựng 1 WeaknessReportDto rỗng cứng (0 topic, Safe,
/// không gợi ý gì) thay vì gọi GetWeaknessReportQueryHandler — trang luôn hiện "an toàn" dù
/// user học kém thế nào. Giờ gọi handler thật (8 pattern detection).
///
/// 🆕 (2026-09-01) Thêm biểu đồ XU HƯỚNG theo thời gian (GetWeaknessTrendQueryHandler) bên
/// cạnh ảnh chụp hiện tại. Truyền qua ViewBag thay vì đổi kiểu @@model của view: view đang gắn
/// với WeaknessReportDto, mà đây là dữ liệu phụ trợ chứ không phải nội dung chính của trang.
/// </summary>
public class AnalysisController : ZenithControllerBase
{
    private readonly GetWeaknessReportQueryHandler _handler;
    private readonly GetWeaknessTrendQueryHandler _trend;

    // 🆕 (2026-09-02, đợt 3) Kế hoạch ôn tập + đường sinh nội dung nhắm chủ đề yếu.
    private readonly GetStudyPlanQueryHandler _plan;
    private readonly GenerateTargetedPracticeCommandHandler _practice;
    // 🆕 (2026-09-13, đợt 12) Gói ôn thi mang đi được.
    private readonly Zenith.Application.Features.Export.Queries.ExportRevisionPackQueryHandler _pack;

    // 🆕 (2026-09-18, đợt 15) Diễn giải các kiểu chọn sai lặp lại thành "bạn đang hiểu nhầm gì".
    private readonly ExplainMisconceptionsQueryHandler _misconceptions;

    // 🆕 (2026-09-19, đợt 16) Truy gốc rễ theo bản đồ khái niệm tiên quyết.
    private readonly FindRootCausesQueryHandler _rootCauses;

    // 🆕 (2026-10-26, đợt 29) Hồ sơ điểm yếu (chẩn đoán 6 yếu tố + ca chữa).
    private readonly Zenith.Application.Features.Analysis.Remediation.RemediationService _remediation;

    public AnalysisController(
        ICurrentUserService currentUser,
        IUnitOfWork uow,
        GetWeaknessReportQueryHandler handler,
        GetWeaknessTrendQueryHandler trend,
        GetStudyPlanQueryHandler plan,
        GenerateTargetedPracticeCommandHandler practice,
        Zenith.Application.Features.Export.Queries.ExportRevisionPackQueryHandler pack,
        ExplainMisconceptionsQueryHandler misconceptions,
        FindRootCausesQueryHandler rootCauses,
        Zenith.Application.Features.Analysis.Remediation.RemediationService remediation)
        : base(currentUser, uow)
    {
        _handler = handler;
        _trend = trend;
        _plan = plan;
        _practice = practice;
        _pack = pack;
        _misconceptions = misconceptions;
        _rootCauses = rootCauses;
        _remediation = remediation;
    }

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) "Bạn đang hiểu nhầm điều gì?" — gọi mô hình MỘT lần cho cả báo
    /// cáo, dựa trên những phương án sai mà người học chọn đi chọn lại.
    ///
    /// POST + antiforgery + hạn mức "ai" vì nó gọi mô hình có tính tiền. Trả JSON để trang
    /// Phân tích chèn kết quả tại chỗ, không phải tải lại cả trang.
    /// </summary>
    // 🆕 (2026-12-24, đợt 61) Mục phụ: ẩn khi Features:Extras tắt (404 — FeatureGateMiddleware).
    [Zenith.Web.Helpers.ExtraFeature]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai")]
    public async Task<IActionResult> Misconceptions(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();

        var kq = await _misconceptions.HandleAsync(new ExplainMisconceptionsQuery { UserId = userId }, ct);
        return Json(new { ok = kq.IsSuccess, text = kq.IsSuccess ? kq.Data : kq.Message });
    }

    /// <summary>
    /// 🆕 (2026-09-19, đợt 16) "NÊN BẮT ĐẦU TỪ ĐÂU" — truy chỗ yếu xuống kiến thức nền.
    ///
    /// Cùng khuôn với Misconceptions ở trên: POST + chống CSRF + hạn mức "ai", trả JSON để
    /// trang chèn kết quả tại chỗ. Đồ thị tiên quyết được dùng lại trong 24 giờ nên phần lớn
    /// lượt bấm KHÔNG tốn lượt gọi mô hình nào — xem PrerequisiteMapCache.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai")]
    public async Task<IActionResult> RootCauses(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();

        var kq = await _rootCauses.HandleAsync(new FindRootCausesQuery { UserId = userId }, ct);
        return Json(new
        {
            ok = kq.IsSuccess,
            message = kq.Message,
            chains = kq.IsSuccess && kq.Data != null
                ? kq.Data.Select(c => new { weakTopic = c.WeakTopic, root = c.Root, path = c.Path, description = c.Description })
                : null
        });
    }

    /// <summary>
    /// 🆕 (2026-09-13, đợt 12) Tải GÓI ÔN THI: chủ đề yếu + câu từng sai + ghi chú của chính
    /// người học, gộp trong một tệp Markdown mở được ở mọi nơi.
    ///
    /// GET (không phải POST) vì nó chỉ đọc và không đổi gì — người dùng bấm được từ thanh địa
    /// chỉ, lưu được vào dấu trang, và trình duyệt tải về như một liên kết bình thường.
    /// </summary>
    // 🆕 (2026-12-24, đợt 61) Mục phụ: ẩn khi Features:Extras tắt (404 — FeatureGateMiddleware).
    [Zenith.Web.Helpers.ExtraFeature]
    public async Task<IActionResult> RevisionPack(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var kq = await _pack.HandleAsync(new Zenith.Application.Features.Export.Queries.ExportRevisionPackQuery { UserId = userId }, ct);
        if (!kq.IsSuccess || kq.Data == null)
        {
            TempData["Error"] = kq.Message;
            return RedirectToAction(nameof(Index));
        }

        return File(System.Text.Encoding.UTF8.GetBytes(kq.Data.Content), kq.Data.ContentType, kq.Data.FileName);
    }

    public async Task<IActionResult> Index(int days = 30)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _handler.HandleAsync(new GetWeaknessReportQuery { UserId = userId.Value });

        // ⚠️ Gọi SAU báo cáo chính, vì chính lời gọi trên có thể vừa ghi thêm một snapshot mới
        // (khi đã quá 6 giờ kể từ lần trước). Gọi trước thì điểm mới nhất sẽ thiếu trên biểu đồ
        // cho tới lần vào trang kế tiếp — sai lệch nhỏ nhưng rất khó hiểu khi gặp phải.
        var trendDays = Math.Clamp(days, 7, 180);
        var trend = await _trend.HandleAsync(new GetWeaknessTrendQuery { UserId = userId.Value, Days = trendDays });

        ViewBag.Trend = trend.Data ?? new WeaknessTrendDto();
        ViewBag.TrendDays = trendDays;

        // 🆕 (2026-09-02, đợt 3) Kế hoạch ôn tập. Cũng gọi SAU báo cáo chính, cùng lý do với
        // biểu đồ xu hướng: nó đọc ảnh chụp gần nhất để biết chủ đề đang lên hay đang tụt.
        var plan = await _plan.HandleAsync(new GetStudyPlanQuery { UserId = userId.Value });
        ViewBag.StudyPlan = plan.Data ?? new StudyPlanDto();

        // 🆕 (2026-10-26, đợt 29) Hồ sơ điểm yếu — phần đầu trang. Có thể chuyển ca "đã vững" sang "tái phát" (xem
        // RemediationService.GetProfileAsync) nên gọi ở đây, mỗi lần mở trang, chứ không qua bộ nhớ đệm.
        var hoSo = await _remediation.GetProfileAsync(userId.Value, HttpContext.RequestAborted);
        ViewBag.Profile = hoSo;

        // 🆕 (2026-11-30, đợt 46) MỘT việc nên làm ngay — chọn từ báo cáo + hồ sơ + ca chữa (NextBestAction, hàm thuần).
        // Ca "Đạt tạm" đang chờ tới hạn kiểm lại thì chưa có gì để làm ⇒ không tính là "đang chữa dở".
        ViewBag.NextAction = Zenith.Application.Features.Analysis.NextBestAction.Choose(result.Data, hoSo.Diagnoses,
            hoSo.OpenCases.Select(c => new Zenith.Application.Features.Analysis.NextBestAction.CaseRef(
                c.Case.Id, c.Case.Topic, c.Due, c.Stage != Zenith.Application.Features.Analysis.RemediationPolicy.Stage.DatTam,
                c.Case.NextCheckAt)).ToList());

        return View(result.Data);
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 3) Sinh nội dung ôn tập cho ĐÚNG chủ đề đang yếu rồi đưa người học
    /// thẳng tới đó — đây là cú bấm khép vòng lặp "đo → tác động → đo lại".
    ///
    /// Có [ValidateAntiForgeryToken] vì đây là thao tác ghi (tạo quiz/flashcard trong DB) và
    /// còn tốn hạn mức API; và [EnableRateLimiting("ai")] cùng nhóm với các đường sinh nội
    /// dung khác để một người bấm liên tục không đốt hết hạn mức của cả hệ thống.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Practice(string topic, bool asFlashcards, Guid? documentId)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _practice.HandleAsync(new GenerateTargetedPracticeCommand
        {
            UserId = userId.Value,
            Topic = topic,
            AsFlashcards = asFlashcards,
            DocumentId = documentId
        });

        if (!result.IsSuccess)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Index");
        }

        TempData["Success"] = result.Message;

        // Đưa thẳng vào việc, không quay lại trang Phân tích rồi bắt tự tìm. Cả điểm mấu chốt
        // của tính năng này là rút chuỗi năm bước thủ công xuống còn một cú bấm.
        return result.Data!.IsFlashcards
            ? RedirectToAction("Review", "Flashcard")
            : RedirectToAction("Take", "Quiz", new { id = result.Data.QuizId });
    }
}
