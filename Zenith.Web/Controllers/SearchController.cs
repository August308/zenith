using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Search.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-08-25) Backend cho modal tìm kiếm ⌘K ở _Layout.cshtml — trước đây handleSearch() trong
/// zenith.js chỉ show "Đang tìm..." vĩnh viễn, không có endpoint nào để gọi.
/// </summary>
public class SearchController : ZenithControllerBase
{
    private readonly GlobalSearchQueryHandler _handler;

    public SearchController(GlobalSearchQueryHandler handler, ICurrentUserService currentUser, IUnitOfWork uow)
        : base(currentUser, uow)
    {
        _handler = handler;
    }

    // 🔧 (2026-12-13, đợt 54.1) Nhận công tắc nhóm chức năng: tắt nhóm game ⇒ ô tìm kiếm ⌘K không trả bài thử thách.
    [HttpGet]
    public async Task<IActionResult> Query(string q, [FromServices] Zenith.Application.Common.FeatureFlags tinhNang)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Unauthorized();

        var results = await _handler.HandleAsync(new GlobalSearchQuery
        {
            UserId = userId.Value, Query = q ?? string.Empty, IncludeGamification = tinhNang.Gamification
        });
        return Json(new { success = true, results });
    }
}
