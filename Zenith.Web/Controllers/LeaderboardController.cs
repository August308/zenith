using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Leaderboard.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-08-25) Bảng xếp hạng — ♻️ port ý tưởng từ LeaderboardController của project cũ
/// EduRAG (đề xuất trong buổi trao đổi tính năng mới), viết lại cho khớp Zenith (không có
/// khoá học/RoleId — chỉ xếp hạng theo điểm quiz trung bình toàn app).
/// </summary>
// 🆕 (2026-12-13, đợt 54) Thuộc nhóm game/động lực: công tắc Features:Gamification tắt ⇒ 404 (FeatureGateMiddleware).
[Zenith.Web.Helpers.GamificationFeature]
public class LeaderboardController : ZenithControllerBase
{
    private readonly GetLeaderboardQueryHandler _handler;

    public LeaderboardController(ICurrentUserService currentUser, IUnitOfWork uow, GetLeaderboardQueryHandler handler)
        : base(currentUser, uow)
    {
        _handler = handler;
    }

    public async Task<IActionResult> Index(string period = "all")
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        if (period != "week" && period != "month") period = "all"; // chặn giá trị lạ từ query string

        var result = await _handler.HandleAsync(new GetLeaderboardQuery { UserId = userId.Value, Period = period });
        // 🔧 (2026-09-03) Kiểm null trước khi trả view.
        // View khai báo @model LeaderboardDto KHÔNG nullable và dùng Model.Period ngay dòng
        // đầu, nên result.Data null sẽ thành NullReferenceException giữa lúc render — đúng
        // cái bẫy đã gây lỗi ở Flashcard/Review trước đây. Hiện handler luôn trả Success nên
        // chưa nổ, nhưng mọi controller khác đều đã kiểm; giữ cho đồng bộ thì lần đổi handler
        // sau này không mở lại lỗ.
        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message ?? "Không tải được bảng xếp hạng";
            return RedirectToAction("Index", "Dashboard");
        }
        return View(result.Data);
    }
}
