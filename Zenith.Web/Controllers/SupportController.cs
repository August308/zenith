using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Support;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Services.Notification.Hubs;
using Zenith.Web.Helpers;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) HỘP THƯ phía sinh viên: mở thư Hỗ trợ / Góp ý, nhắn qua lại với Admin.
/// Tin nhắn lưu trước, phát thời gian thực sau (SupportHub chỉ là loa — xem chú thích ở đó), nên
/// người nhận đang offline vẫn thấy tin khi mở lại trang, và chuông báo có tin chưa đọc.
/// </summary>
public class SupportController : ZenithControllerBase
{
    private readonly IHubContext<SupportHub> _hub;
    public SupportController(ICurrentUserService currentUser, IUnitOfWork uow, IHubContext<SupportHub> hub) : base(currentUser, uow) { _hub = hub; }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var ds = (await Uow.SupportThreads.FindAsync(t => t.UserId == userId, ct)).OrderByDescending(t => t.LastMessageAtUtc)
            .Select(SupportThreadInfo.From).ToList();
        return View(ds);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int kind, string? subject, string? body, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var loi = SupportRules.Validate(subject, body, isNewThread: true);
        if (!SupportRules.IsValidKind(kind)) loi.Add("Loại thư không hợp lệ.");
        if (loi.Count > 0) { TempData["Error"] = string.Join(" ", loi); return RedirectToAction(nameof(Index)); }

        var now = DateTime.UtcNow;
        var thread = new SupportThread { UserId = userId, Kind = kind, Subject = subject!.Trim(), LastMessageAtUtc = now, AdminUnread = true, UserUnread = false };
        await Uow.SupportThreads.AddAsync(thread, ct);
        await Uow.SupportMessages.AddAsync(new SupportMessage { ThreadId = thread.Id, SenderId = userId, FromAdmin = false, Body = body!.Trim() }, ct);
        await Uow.SaveChangesAsync(ct);

        // Báo nhóm Admin có thư mới (toast + chuông). Lỗi phát sóng KHÔNG được làm hỏng request:
        // tin đã lưu, Admin vẫn thấy khi mở hộp thư — thời gian thực chỉ là tiện ích.
        try { await _hub.Clients.Group(SupportHub.AdminsGroup).SendAsync("SupportThreadNew", new { threadId = thread.Id, subject = thread.Subject, kind = SupportRules.KindLabel(kind) }, ct); } catch { }
        TempData["Success"] = "Đã gửi. Admin sẽ trả lời ngay khi có thể — bạn sẽ thấy trong chuông thông báo.";
        return RedirectToAction(nameof(Thread), new { id = thread.Id });
    }

    public async Task<IActionResult> Thread(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var t = await Uow.SupportThreads.GetByIdAsync(id, ct);
        if (t == null || t.UserId != userId) return NotFound();
        if (t.UserUnread) { t.UserUnread = false; await Uow.SaveChangesAsync(ct); }
        var msgs = (await Uow.SupportMessages.FindAsync(m => m.ThreadId == id, ct)).OrderBy(m => m.CreatedAt).Select(SupportMessageInfo.From).ToList();
        ViewBag.IsAdminView = false;
        ViewBag.Messages = msgs;
        ViewBag.PeerName = "Admin Zenith";
        return View("Thread", SupportThreadInfo.From(t));
    }

    /// <summary>Nhắn tiếp. Trả JSON cho JS (không tải lại trang); không có JS thì chuyển hướng như form thường.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(Guid id, string? body, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();
        var t = await Uow.SupportThreads.GetByIdAsync(id, ct);
        if (t == null || t.UserId != userId) return NotFound();
        var loi = SupportRules.Validate(null, body, false);
        // 🔧 (2026-12-09, đợt 50) Đường form thường (khi JS hỏng) trước đây quay lại trang mà không nói gì — người dùng tưởng đã gửi.
        if (loi.Count > 0)
        {
            if (LaJson()) return BadRequest(new { error = string.Join(" ", loi) });
            TempData["Error"] = string.Join(" ", loi);
            return RedirectToAction(nameof(Thread), new { id });
        }

        var msg = await SupportMessaging.AppendAsync(Uow, _hub, t, userId, fromAdmin: false, body!.Trim(), CurrentUserEntity?.FullName ?? "Sinh viên", ct);
        return LaJson() ? Json(msg) : RedirectToAction(nameof(Thread), new { id });
    }

    private bool LaJson() => Request.IsBackgroundFetch();
}

/// <summary>
/// 🆕 (2026-09-12, đợt 10) MỘT đường ghi tin nhắn dùng chung cho sinh viên và Admin: lưu tin, cập
/// nhật trạng thái + cờ chưa đọc theo SupportRules, rồi phát sóng. Hai controller tự viết mỗi bên
/// một bản thì sớm muộn một bên quên bật cờ chưa đọc — và chuông của bên kia im lặng.
/// </summary>
public static class SupportMessaging
{
    public static async Task<object> AppendAsync(IUnitOfWork uow, IHubContext<SupportHub> hub, SupportThread t,
        Guid senderId, bool fromAdmin, string body, string senderName, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var m = new SupportMessage { ThreadId = t.Id, SenderId = senderId, FromAdmin = fromAdmin, Body = body, CreatedAt = now };
        await uow.SupportMessages.AddAsync(m, ct);
        t.LastMessageAtUtc = now;
        t.Status = (int)SupportRules.NextStatusOnMessage((SupportRules.Status)t.Status, fromAdmin);
        if (fromAdmin) { t.UserUnread = true; t.AdminUnread = false; }
        else { t.AdminUnread = true; t.UserUnread = false; }
        await uow.SaveChangesAsync(ct);

        var payload = new
        {
            id = m.Id, threadId = t.Id, body = m.Body, fromAdmin, senderName,
            at = VietnamTime.FromUtc(now).ToString("HH:mm dd/MM"),
            status = SupportRules.StatusLabel(t.Status)
        };
        try
        {
            await hub.Clients.Group($"user-{t.UserId}").SendAsync("SupportMessage", payload, ct);
            await hub.Clients.Group(SupportHub.AdminsGroup).SendAsync("SupportMessage", payload, ct);
        }
        catch { /* tin đã lưu — người nhận thấy khi tải lại trang; xem chú thích ở SupportController.Create */ }
        return payload;
    }
}
