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

    [HttpGet]
    public async Task<IActionResult> Query(string q)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Unauthorized();

        var results = await _handler.HandleAsync(new GlobalSearchQuery { UserId = userId.Value, Query = q ?? string.Empty });
        return Json(new { success = true, results });
    }
}
