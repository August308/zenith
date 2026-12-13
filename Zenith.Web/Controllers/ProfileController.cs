using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Profile.Commands;
using Zenith.Application.Features.Profile.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-08-29) F-AU-06 — Hồ sơ cá nhân.
/// Đây là yêu cầu chức năng DUY NHẤT của Phase 1 chưa từng được làm: entity User đã có sẵn
/// AvatarUrl, XpPoints, LastLogin và CloudinaryStorageService đã chạy tốt với tài liệu, nhưng
/// không có màn hình nào để người dùng xem hay sửa thông tin của chính mình.
/// </summary>
public class ProfileController : ZenithControllerBase
{
    private readonly GetProfileQueryHandler _get;
    private readonly UpdateProfileCommandHandler _update;

    public ProfileController(
        GetProfileQueryHandler get,
        UpdateProfileCommandHandler update,
        ICurrentUserService currentUser,
        IUnitOfWork uow) : base(currentUser, uow)
    {
        _get = get; _update = update;
    }

    // 🔧 (2026-12-13, đợt 54.1) Nhận công tắc nhóm chức năng qua [FromServices] — chỉ action này cần.
    public async Task<IActionResult> Index([FromServices] Zenith.Application.Common.FeatureFlags tinhNang)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _get.HandleAsync(new GetProfileQuery { UserId = userId.Value, IncludeGamification = tinhNang.Gamification });
        if (!result.IsSuccess || result.Data == null) return RedirectToAction("Login", "Auth");

        // 🆕 (2026-09-13, đợt 12) Bộ sưu tập huy hiệu ĐẦY ĐỦ. Bảng điều khiển chỉ khoe vài cái;
        // đây là nơi xem hết, kể cả những cái còn xa — vào đây là chủ động đi xem, khác với
        // trang đầu tiên sau khi đăng nhập.
        // 🔧 (2026-12-13, đợt 54.1) Nhóm game tắt ⇒ không tính: view không vẽ, còn LoadAsync chạy lại cả bộ truy vấn (tài liệu, quiz, lượt làm, thẻ, nhật ký).
        if (tinhNang.Gamification)
            ViewBag.Badges = Zenith.Application.Features.Dashboard.Achievements.Build(
                await Zenith.Application.Features.Dashboard.AchievementsLoader.LoadAsync(Uow, userId.Value));

        // 🆕 (2026-10-07, đợt 23) Hạn mức AI hôm nay — cho người học thấy mình còn bao nhiêu lượt
        // TRƯỚC khi bị chặn, thay vì chỉ biết tới hạn mức lúc đã đụng trần.
        if (HttpContext.RequestServices.GetService(typeof(Zenith.Application.Common.AiDailyQuota))
            is Zenith.Application.Common.AiDailyQuota hanMuc)
        {
            ViewBag.AiUsed = hanMuc.UsedToday(userId.Value, DateTime.UtcNow);
            ViewBag.AiLimit = hanMuc.Limit;
        }

        return View(result.Data);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(string fullName, IFormFile? avatar)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var command = new UpdateProfileCommand { UserId = userId.Value, FullName = fullName ?? string.Empty };

        // Controller mở stream rồi truyền xuống — tầng Application không được biết IFormFile
        // (kiểu của ASP.NET Core) để không phá chiều phụ thuộc Clean Architecture.
        // "using" đặt ở đây nên stream chỉ đóng SAU khi handler dùng xong.
        if (avatar != null && avatar.Length > 0)
        {
            using var stream = avatar.OpenReadStream();
            command.AvatarStream   = stream;
            command.AvatarFileName = avatar.FileName;
            command.AvatarSize     = avatar.Length;

            var uploaded = await _update.HandleAsync(command);
            SetFeedback(uploaded.IsSuccess, uploaded.Message, uploaded.Errors);
            return RedirectToAction("Index");
        }

        var result = await _update.HandleAsync(command);
        SetFeedback(result.IsSuccess, result.Message, result.Errors);
        return RedirectToAction("Index");
    }

    /// <summary>Gom việc gán TempData về 1 chỗ để 2 nhánh trên không lặp code.</summary>
    private void SetFeedback(bool success, string message, List<string> errors)
    {
        if (success) TempData["Success"] = message;
        else TempData["Error"] = errors.Count > 0 ? string.Join(" · ", errors) : message;
    }
}
