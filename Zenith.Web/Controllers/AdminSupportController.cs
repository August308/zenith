using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Support;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Services.Notification.Hubs;
using Zenith.Web.Helpers;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) HỘP THƯ phía Admin: mọi thư Hỗ trợ / Góp ý, lọc theo loại + trạng thái,
/// trả lời, chuyển trạng thái. Cả nhóm Admin dùng chung một hộp (xem SupportThread.AdminUnread).
/// </summary>
[Route("admin/support")]
public class AdminSupportController : AdminControllerBase
{
    private readonly IHubContext<SupportHub> _hub;
    public AdminSupportController(ICurrentUserService currentUser, IUnitOfWork uow, IHubContext<SupportHub> hub) : base(currentUser, uow) { _hub = hub; }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? kind = null, int? status = null, CancellationToken ct = default)
    {
        // Lọc ngay trong SQL (không GetAllAsync rồi lọc trong bộ nhớ — hộp thư của cả trường sẽ
        // to dần mãi). Mặc định ẩn thư "Đã xong": hộp thư là danh sách VIỆC CẦN LÀM.
        var xong = (int)SupportRules.Status.Done;
        var ds = (await Uow.SupportThreads.FindAsync(
                t => (kind == null || t.Kind == kind) && (status == null ? t.Status != xong : t.Status == status), ct))
            .OrderByDescending(t => t.AdminUnread).ThenByDescending(t => t.LastMessageAtUtc)
            .ToList();
        var ids = ds.Select(t => t.UserId).Distinct().ToList();
        ViewBag.Names = ids.Count == 0 ? new Dictionary<Guid, string>()
            : (await Uow.Users.FindAsync(u => ids.Contains(u.Id), ct)).ToDictionary(u => u.Id, u => u.FullName);
        ViewBag.Kind = kind;
        ViewBag.Status = status;
        return View("~/Views/AdminSupport/Index.cshtml", ds.Select(SupportThreadInfo.From).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Thread(Guid id, CancellationToken ct)
    {
        var t = await Uow.SupportThreads.GetByIdAsync(id, ct);
        if (t == null) return NotFound();
        if (t.AdminUnread) { t.AdminUnread = false; await Uow.SaveChangesAsync(ct); }
        var u = await Uow.Users.GetByIdAsync(t.UserId, ct);
        ViewBag.IsAdminView = true;
        ViewBag.Messages = (await Uow.SupportMessages.FindAsync(m => m.ThreadId == id, ct)).OrderBy(m => m.CreatedAt).Select(SupportMessageInfo.From).ToList();
        ViewBag.PeerName = u?.FullName ?? "(tài khoản đã xoá)";
        ViewBag.PeerEmail = u?.Email;
        return View("~/Views/Support/Thread.cshtml", SupportThreadInfo.From(t));
    }

    [HttpPost("{id:guid}/send")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(Guid id, string? body, CancellationToken ct)
    {
        var t = await Uow.SupportThreads.GetByIdAsync(id, ct);
        if (t == null) return NotFound();
        var loi = SupportRules.Validate(null, body, false);
        var laJson = Request.IsBackgroundFetch();
        // 🔧 (2026-12-09, đợt 50) Như SupportController.Send: đường form thường phải báo lỗi, không quay lại trang im lặng.
        if (loi.Count > 0)
        {
            if (laJson) return BadRequest(new { error = string.Join(" ", loi) });
            TempData["Error"] = string.Join(" ", loi);
            return Redirect($"/admin/support/{id}");
        }
        var msg = await SupportMessaging.AppendAsync(Uow, _hub, t, CurrentUser.UserId!.Value, fromAdmin: true, body!.Trim(), "Admin · " + (CurrentUserEntity?.FullName ?? ""), ct);
        return laJson ? Json(msg) : Redirect($"/admin/support/{id}");
    }

    [HttpPost("{id:guid}/status")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(Guid id, int status, CancellationToken ct)
    {
        var t = await Uow.SupportThreads.GetByIdAsync(id, ct);
        if (t == null || !SupportRules.IsValidStatus(status)) return NotFound();
        t.Status = status;
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã chuyển sang \"{SupportRules.StatusLabel(status)}\".";
        return Redirect($"/admin/support/{id}");
    }
}
