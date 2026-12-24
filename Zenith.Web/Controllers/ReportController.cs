using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Reports.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) BÁO CÁO TIẾN BỘ TUẦN — /report.
///
///   /report                    báo cáo tuần này của chính mình
///   /report?week=2             lùi hai tuần (tối đa WeeklyReport.MaxWeeksBack)
///   /report?student={id}       GÓC NHÌN GIẢNG VIÊN: Admin xem báo cáo của một sinh viên
///
/// Chỉ đọc (GET), không gọi AI — mở trang không tốn lượt nào. "Xuất PDF" là in của trình duyệt với
/// bố cục in riêng (@media print trong zenith-ui.css mục 8): không thêm thư viện tạo PDF phía máy chủ,
/// và bản PDF giữ đúng phông tiếng Việt mà trình duyệt đã có.
/// Kiểm quyền (sinh viên chỉ xem của mình) nằm trong handler — controller không tự quyết.
/// </summary>
// 🆕 (2026-12-24, đợt 61) Thuộc nhóm mục phụ: công tắc Features:Extras tắt ⇒ 404 (FeatureGateMiddleware).
[Zenith.Web.Helpers.ExtraFeature]
public class ReportController : ZenithControllerBase
{
    private readonly GetWeeklyReportQueryHandler _weekly;

    public ReportController(GetWeeklyReportQueryHandler weekly, ICurrentUserService currentUser, IUnitOfWork uow)
        : base(currentUser, uow)
    {
        _weekly = weekly;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int week = 0, Guid? student = null, CancellationToken ct = default)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _weekly.HandleAsync(new GetWeeklyReportQuery
        {
            ViewerId = userId.Value,
            StudentId = student,
            WeeksBack = week
        }, ct);

        if (!result.IsSuccess) return NotFound();
        return View(result.Data);
    }
}
