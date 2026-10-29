using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Sinh viên đánh dấu ĐÃ ĐỌC cảnh báo của Admin (nút trong popup).
/// POST + chống CSRF: GET thì một thẻ &lt;img&gt; trên trang lạ cũng "đọc hộ" được, và Admin sẽ
/// thấy "đã xem" dù sinh viên chưa hề thấy popup.
/// </summary>
public class AlertController : ZenithControllerBase
{
    public AlertController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();
        var a = await Uow.StudentAlerts.GetByIdAsync(id, ct);
        // Cảnh báo của người khác ⇒ 404, không phải 403 — không xác nhận Id đó có tồn tại.
        if (a == null || a.ToUserId != userId) return NotFound();
        if (a.ReadAtUtc == null)
        {
            a.ReadAtUtc = DateTime.UtcNow;
            await Uow.SaveChangesAsync(ct);
        }
        return Ok(new { ok = true });
    }
}
