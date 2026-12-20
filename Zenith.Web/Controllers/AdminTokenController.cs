using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Tokens;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Trang quản trị VÍ TOKEN: hệ thống đã dùng bao nhiêu token, ai dùng nhiều, các đơn nạp gần đây,
/// và ba thao tác tay — tặng token, đặt lại phần miễn phí, "dùng hết phiên" để trình diễn đường chặn → nạp → dùng tiếp.
/// Kế thừa AdminControllerBase ⇒ người không phải Admin nhận 404.
/// </summary>
[Route("admin/tokens")]
public class AdminTokenController : AdminControllerBase
{
    private readonly TokenService _tokens;
    private readonly VnPayConfig _vnpay;

    public AdminTokenController(ICurrentUserService currentUser, IUnitOfWork uow, TokenService tokens, VnPayConfig vnpay)
        : base(currentUser, uow)
    {
        _tokens = tokens;
        _vnpay = vnpay;
    }

    public sealed record PageModel(AdminTokenOverview Overview, TokenSettings Settings, string PaymentMode,
        string IpnUrl, string ReturnUrl, DateTime NowUtc);

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var bayGio = DateTime.UtcNow;
        var goc = $"{Request.Scheme}://{Request.Host}";
        var cach = _vnpay.IsConfigured ? "vnpay" : _tokens.Settings.AllowSimulated ? "simulated" : "off";
        return View("~/Views/AdminToken/Index.cshtml", new PageModel(
            await _tokens.GetAdminOverviewAsync(bayGio, ct), _tokens.Settings, cach,
            goc + "/token/vnpay-ipn", _vnpay.ReturnUrl ?? goc + "/token/vnpay-return", bayGio));
    }

    /// <summary>Tặng token cho một người, tìm theo email (Admin gõ email, không phải chọn từ danh sách dài).</summary>
    [HttpPost("grant")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Grant(string? email, long tokens, string? note, CancellationToken ct)
    {
        var nguoi = string.IsNullOrWhiteSpace(email) ? null : await Uow.Users.GetByEmailAsync(email.Trim().ToLowerInvariant(), ct);
        if (nguoi == null)
        {
            TempData["Error"] = "Không tìm thấy người dùng có email này.";
            return Redirect("/admin/tokens");
        }
        var kq = await _tokens.GrantAsync(CurrentUser.UserId!.Value, nguoi.Id, tokens, note, DateTime.UtcNow, ct);
        TempData[kq.IsSuccess ? "Success" : "Error"] = kq.IsSuccess
            ? $"Đã tặng {TokenCatalog.Number(tokens)} token cho {nguoi.Email}."
            : kq.Message;
        return Redirect("/admin/tokens");
    }

    /// <summary>
    /// "exhaust" = dùng hết token của phiên hiện tại (trình diễn bị chặn → nạp → dùng tiếp); "reset" = trả phần miễn
    /// phí của phiên và tuần về 0. Token đã nạp không bị đụng tới.
    /// </summary>
    [HttpPost("free")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetFree(Guid userId, string? mode, CancellationToken ct)
    {
        if (mode != "exhaust" && mode != "reset")
        {
            TempData["Error"] = "Thao tác không hợp lệ.";
            return Redirect("/admin/tokens");
        }
        var ok = await _tokens.SetFreeUsageAsync(userId, mode == "exhaust", DateTime.UtcNow, ct);
        TempData[ok ? "Success" : "Error"] = !ok
            ? "Không tìm thấy người dùng."
            : mode == "exhaust"
                ? "Đã đánh dấu người này dùng hết token của phiên hiện tại."
                : "Đã trả phần miễn phí của phiên và tuần về 0.";
        return Redirect("/admin/tokens");
    }
}
