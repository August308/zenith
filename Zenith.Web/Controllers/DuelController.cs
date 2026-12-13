using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) Trang THI ĐẤU 1-1. Controller chỉ dựng màn hình và đưa xuống danh
/// sách quiz được phép dùng; toàn bộ trận đấu chạy qua DuelHub (SignalR) — xem chú thích ở đó.
/// </summary>
// 🆕 (2026-12-13, đợt 54) Thuộc nhóm game/động lực: công tắc Features:Gamification tắt ⇒ 404 (FeatureGateMiddleware).
[Zenith.Web.Helpers.GamificationFeature]
public class DuelController : ZenithControllerBase
{
    public DuelController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    public async Task<IActionResult> Index(string? code = null, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        // Quiz dùng được: của chính mình, và quiz đã phát hành của các khoá mình đang học.
        // Cùng điều kiện mà DuelHub.Tao kiểm lại ở máy chủ — danh sách này chỉ để chọn cho tiện,
        // không phải lớp bảo vệ (người dùng gửi thẳng quizId khác vẫn bị hub từ chối).
        var cuaToi = (await Uow.Quizzes.GetByUserIdAsync(userId, ct)).Where(q => q.TotalQuestions > 0 && q.IsActive).ToList();

        var khoaCuaToi = (await Uow.Enrollments.FindAsync(e => e.UserId == userId, ct)).Select(e => e.CourseId).ToList();
        var quizKhoa = khoaCuaToi.Count == 0
            ? new List<Zenith.Domain.Entities.Quiz>()
            : (await Uow.Quizzes.FindAsync(q => q.CourseId != null && khoaCuaToi.Contains(q.CourseId.Value) && q.IsActive && q.IsPublished, ct)).ToList();

        ViewBag.Code = Zenith.Application.Features.Quizzes.DuelRules.Normalize(code);
        return View(cuaToi.Concat(quizKhoa)
            .GroupBy(q => q.Id).Select(g => g.First())
            .OrderByDescending(q => q.CreatedAt)
            .Select(q => (q.Id, q.Title, q.TotalQuestions))
            .ToList());
    }
}
