using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Dashboard.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🔧 (2026-08-25) Kế thừa ZenithControllerBase — trước đây tự set ViewBag.UserLevel/UserXp thủ công
/// (đúng giá trị, không phải hardcode) nhưng KHÔNG set ViewBag.FlashcardDue, nên badge số thẻ cần
/// ôn ở sidebar luôn ẩn khi đứng ở trang Dashboard (trang đầu tiên user thấy sau khi đăng nhập).
/// </summary>
public class DashboardController : ZenithControllerBase
{
    private readonly GetDashboardQueryHandler _handler;
    private readonly Zenith.Application.Common.FeatureFlags _tinhNang;

    // 🔧 (2026-12-13, đợt 54) Nhận thêm công tắc nhóm chức năng: tắt nhóm game ⇒ không có "Thử thách hôm nay", không tính
    // huy hiệu, con số "N quiz" không đếm bài thử thách (đợt 54.1) — xem GetDashboardQuery.IncludeGamification.
    public DashboardController(GetDashboardQueryHandler handler, ICurrentUserService currentUser, IUnitOfWork uow,
        Zenith.Application.Common.FeatureFlags tinhNang)
        : base(currentUser, uow)
    {
        _handler = handler;
        _tinhNang = tinhNang;
    }

    public async Task<IActionResult> Index()
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _handler.HandleAsync(new GetDashboardQuery { UserId = userId.Value, IncludeGamification = _tinhNang.Gamification, IncludeExtras = _tinhNang.Extras });
        if (!result.IsSuccess) return RedirectToAction("Login", "Auth");

        ViewBag.UserLevel = result.Data!.Level;
        ViewBag.UserXp    = result.Data.TotalXp;
        return View(result.Data);
    }
}
