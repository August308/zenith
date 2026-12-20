using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Tokens;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) VÍ TOKEN CỦA NGƯỜI HỌC: xem còn bao nhiêu, dùng vào việc gì, nạp thêm qua VNPay.
///
/// ━━ LUỒNG NẠP ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   1. POST /token/buy (form có token chống CSRF) ⇒ tạo đơn "chờ" ⇒ chuyển hướng sang VNPay (URL đã ký).
///   2. VNPay gọi GET /token/vnpay-ipn (máy chủ → máy chủ) ⇒ kiểm chữ ký, số tiền ⇒ cộng token ⇒ trả RspCode.
///   3. Trình duyệt quay về GET /token/vnpay-return ⇒ kiểm chữ ký ⇒ hiện kết quả. Mặc định trang này CŨNG cộng token
///      nếu IPN chưa tới ("Vnpay:CreditOnReturn") — xem chú thích ở action.
/// Chưa cấu hình VNPay ⇒ bước 1 chuyển sang trang THANH TOÁN MÔ PHỎNG (ghi rõ trên trang), để demo trên máy không có khoá.
///
/// ━━ VÌ SAO HAI ACTION VNPay MỞ CHO NGƯỜI CHƯA ĐĂNG NHẬP ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • IPN do máy chủ VNPay gọi — không có cookie của ai cả.
///   • Trang quay về: cookie đăng nhập đặt SameSite=Strict, mà lượt chuyển từ cổng VNPay về là điều hướng
///     KHÁC trang ⇒ trình duyệt không gửi cookie. Đòi đăng nhập ở đây là người vừa trả tiền bị đá sang trang Đăng nhập.
/// Cả hai chỉ tin chữ ký HMAC (chỉ VNPay và Zenith biết khoá), không tin gì khác trong URL. Đã thêm vào danh sách
/// action vô danh đã duyệt của PhanQuyenTests.
/// </summary>
[Route("token")]
public class TokenController : ZenithControllerBase
{
    private readonly TokenService _tokens;
    private readonly VnPayConfig _vnpay;
    private readonly IConfiguration _config;
    private readonly ILogger<TokenController> _logger;

    public TokenController(ICurrentUserService currentUser, IUnitOfWork uow, TokenService tokens, VnPayConfig vnpay,
        IConfiguration config, ILogger<TokenController> logger) : base(currentUser, uow)
    {
        _tokens = tokens;
        _vnpay = vnpay;
        _config = config;
        _logger = logger;
    }

    /// <summary>Cách nạp đang dùng: "vnpay", "simulated" hoặc "off".</summary>
    public string PaymentMode => _vnpay.IsConfigured ? "vnpay" : _tokens.Settings.AllowSimulated ? "simulated" : "off";

    /// <summary>
    /// Trang quay về có cộng token không khi IPN chưa tới. Mặc định CÓ: IPN chỉ tới được một địa chỉ công khai đã khai
    /// trong cổng VNPay — chạy ở localhost hay quên khai thì không bao giờ có IPN và người dùng trả tiền mà không nhận
    /// token. An toàn vì cùng luật với IPN: chữ ký HMAC, số tiền khớp đơn, và đơn chỉ chuyển "chờ → đã thanh toán" MỘT
    /// lần (Status là token đồng thời). Tài liệu VNPay khuyên chỉ IPN được cập nhật — muốn theo đúng, đặt false.
    /// </summary>
    private bool CreditOnReturn => !bool.TryParse(_config["Vnpay:CreditOnReturn"], out var b) || b;

    public sealed record PageModel(TokenPageData Data, string PaymentMode, bool IsAdmin, DateTime NowUtc);

    public sealed record ResultModel(bool Success, string Title, string Message, TokenOrderRow? Order, bool Simulated);

    public sealed record SimulateModel(TokenOrderRow Order);

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var bayGio = DateTime.UtcNow;
        var duLieu = await _tokens.GetPageAsync(userId, bayGio, ct);
        return View("~/Views/Token/Index.cshtml", new PageModel(duLieu, PaymentMode, IsAdmin, bayGio));
    }

    /// <summary>Số liệu cho ô đếm token trên thanh trên (zenith.js mục F). Admin không bị đếm ⇒ "exempt".</summary>
    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();
        if (IsAdmin) return Json(new { exempt = true });
        var bayGio = DateTime.UtcNow;
        var s = await _tokens.GetSnapshotAsync(userId, bayGio, ct);
        return Json(new
        {
            exempt = false,
            available = s.Available,
            availableText = TokenCatalog.Compact(s.Available),
            free = s.FreeAvailable,
            paid = s.Paid,
            canStart = s.CanStart,
            block = s.Block.ToString().ToLowerInvariant(),
            window = new
            {
                used = s.WindowUsed, limit = s.WindowLimit, hours = s.WindowHours, percent = s.WindowPercentUsed,
                resets = s.WindowResetsAtUtc is DateTime w ? TokenCatalog.ResetLabel(w, bayGio) : null
            },
            week = new
            {
                used = s.WeekUsed, limit = s.WeekLimit, percent = s.WeekPercentUsed,
                resets = TokenCatalog.ResetLabel(s.WeekResetsAtUtc, bayGio)
            },
            text = new
            {
                window = $"{TokenCatalog.Number(s.WindowUsed)} / {TokenCatalog.Number(s.WindowLimit)}",
                week = $"{TokenCatalog.Number(s.WeekUsed)} / {TokenCatalog.Number(s.WeekLimit)}",
                paid = TokenCatalog.Number(s.Paid),
                available = TokenCatalog.Number(s.Available)
            },
            message = s.CanStart ? null : TokenCatalog.BlockedMessage(s, bayGio)
        });
    }

    /// <summary>Bấm "Nạp" một gói ⇒ tạo đơn chờ ⇒ sang VNPay (hoặc trang mô phỏng).</summary>
    [HttpPost("buy")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Buy(string? package, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        if (IsAdmin)
        {
            TempData["Error"] = "Tài khoản Admin không bị giới hạn token nên không cần nạp.";
            return Redirect("/token");
        }
        var cach = PaymentMode;
        if (cach == "off")
        {
            TempData["Error"] = "Chức năng nạp token đang tạm tắt.";
            return Redirect("/token");
        }

        var bayGio = DateTime.UtcNow;
        var kq = await _tokens.CreateOrderAsync(userId, package,
            cach == "vnpay" ? TokenService.ProviderVnPay : TokenService.ProviderSimulated, bayGio, ct);
        if (!kq.IsSuccess || kq.Data is not TokenOrderRow don)
        {
            TempData["Error"] = kq.Message;
            return Redirect("/token");
        }

        if (cach == "simulated") return Redirect($"/token/simulate/{don.Id}");

        var url = VnPay.BuildPaymentUrl(_vnpay, new VnPayRequest(
            don.TxnRef, don.AmountVnd,
            $"Nap {don.Tokens} token Zenith don {don.TxnRef}",
            _vnpay.ReturnUrl ?? $"{Request.Scheme}://{Request.Host}/token/vnpay-return",
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "",
            VietnamTime.FromUtc(bayGio)));
        _logger.LogInformation("Đơn nạp {TxnRef} ({Tokens} token, {Amount}đ) chuyển sang VNPay", don.TxnRef, don.Tokens, don.AmountVnd);
        return Redirect(url);
    }

    /// <summary>
    /// IPN của VNPay. Trả JSON {RspCode, Message} theo đúng tài liệu; mã 00 và 02 làm VNPay ngừng gọi lại, mã khác thì
    /// VNPay gọi lại tối đa 10 lần — nên lỗi tạm thời (99) là lỗi nên được gọi lại.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("vnpay-ipn")]
    public async Task<IActionResult> VnPayIpn(CancellationToken ct)
    {
        if (!_vnpay.IsConfigured) return TraLoiIpn(VnPayIpnCode.Unknown);
        try
        {
            var kq = await _tokens.ConfirmVnPayAsync(TruyVan(), _vnpay.HashSecret, DateTime.UtcNow, ct);
            _logger.LogInformation("VNPay IPN {TxnRef}: {Code} (phản hồi {Resp}, cộng token: {Credited})",
                kq.Result?.TxnRef, kq.RspCode, kq.Result?.ResponseCode, kq.CreditedNow);
            return TraLoiIpn(kq.RspCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "VNPay IPN lỗi");
            return TraLoiIpn(VnPayIpnCode.Unknown);
        }
    }

    /// <summary>
    /// Trả lời IPN đúng tên trường "RspCode" / "Message" VIẾT HOA chữ đầu như tài liệu VNPay. KHÔNG dùng Json(...) của MVC:
    /// nó đổi tên thuộc tính sang camelCase ("rspCode") — VNPay không nhận ra câu trả lời, coi như lỗi và gọi lại 10 lần
    /// (test HoiQuyDot55 bắt đúng lỗi này ở lần chạy đầu).
    /// </summary>
    private ContentResult TraLoiIpn(string ma)
        => Content(System.Text.Json.JsonSerializer.Serialize(new { RspCode = ma, Message = VnPayIpnCode.Message(ma) }),
            "application/json");

    /// <summary>Trình duyệt quay về từ VNPay. Không cần đăng nhập — xem chú thích lớp.</summary>
    [AllowAnonymous]
    [HttpGet("vnpay-return")]
    public async Task<IActionResult> VnPayReturn(CancellationToken ct)
    {
        var truyVan = TruyVan();
        if (!_vnpay.IsConfigured || !VnPay.VerifySignature(truyVan, _vnpay.HashSecret))
            return KetQua(new ResultModel(false, "Không xác nhận được giao dịch",
                "Chữ ký của phản hồi không hợp lệ nên Zenith không ghi nhận giao dịch này. Nếu tài khoản của bạn đã bị trừ "
                + "tiền, hãy nhắn Admin kèm mã đơn để được đối soát.", null, false));

        var kq = VnPay.ReadResult(truyVan);
        TokenOrderRow? don = null;
        if (CreditOnReturn)
        {
            var xacNhan = await _tokens.ConfirmVnPayAsync(truyVan, _vnpay.HashSecret, DateTime.UtcNow, ct);
            don = xacNhan.Order;
            if (xacNhan.RspCode is VnPayIpnCode.OrderNotFound or VnPayIpnCode.InvalidAmount)
                return KetQua(new ResultModel(false, "Không khớp đơn nạp",
                    "Giao dịch không khớp với đơn nạp nào của Zenith (mã đơn hoặc số tiền khác). Hãy nhắn Admin kèm mã "
                    + "giao dịch để được đối soát.", don, false));
        }

        var thanhCong = kq?.Success == true;
        return KetQua(new ResultModel(thanhCong,
            thanhCong ? "Nạp token thành công" : "Giao dịch chưa thành công",
            thanhCong
                ? (CreditOnReturn
                    ? "Token đã được cộng vào ví của bạn."
                    : "VNPay đã báo thanh toán thành công. Token được cộng ngay khi Zenith nhận được xác nhận của VNPay (thường trong vài giây).")
                : VnPay.ResponseMessage(kq?.ResponseCode) + " Bạn chưa bị trừ token nào; có thể nạp lại bất cứ lúc nào.",
            don, false));
    }

    // ── Thanh toán mô phỏng (chỉ khi chưa cấu hình VNPay) ───────────────────────────────────────────────────────────

    [HttpGet("simulate/{id:guid}")]
    public async Task<IActionResult> Simulate(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var don = await _tokens.GetOrderAsync(userId, id, ct);
        if (don == null || don.Provider != TokenService.ProviderSimulated) return NotFound();
        if (don.Status != TopUpStatus.Pending) return Redirect($"/token/order/{id}");
        return View("~/Views/Token/Simulate.cshtml", new SimulateModel(don));
    }

    [HttpPost("simulate/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SimulateConfirm(Guid id, string? choice, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var kq = await _tokens.CompleteSimulatedAsync(userId, id, choice == "pay", DateTime.UtcNow, ct);
        if (!kq.IsSuccess)
        {
            if (kq.StatusCode == 404) return NotFound();
            TempData["Error"] = kq.Message;
            return Redirect("/token");
        }
        return Redirect($"/token/order/{id}");
    }

    /// <summary>Kết quả một đơn của chính người dùng (sau thanh toán mô phỏng).</summary>
    [HttpGet("order/{id:guid}")]
    public async Task<IActionResult> Order(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var don = await _tokens.GetOrderAsync(userId, id, ct);
        if (don == null) return NotFound();
        var mp = don.Provider == TokenService.ProviderSimulated;
        return don.Status switch
        {
            TopUpStatus.Paid => KetQua(new ResultModel(true, "Nạp token thành công",
                $"Đã cộng {TokenCatalog.Number(don.Tokens)} token vào ví của bạn.", don, mp)),
            TopUpStatus.Pending => mp ? Redirect($"/token/simulate/{id}") : KetQua(new ResultModel(false,
                "Đơn đang chờ thanh toán", "Zenith chưa nhận được xác nhận thanh toán của đơn này.", don, mp)),
            TopUpStatus.Cancelled => KetQua(new ResultModel(false, "Đã huỷ giao dịch",
                "Bạn đã huỷ giao dịch. Chưa có khoản nào bị trừ.", don, mp)),
            _ => KetQua(new ResultModel(false, "Giao dịch chưa thành công",
                VnPay.ResponseMessage(don.ResponseCode), don, mp))
        };
    }

    private IActionResult KetQua(ResultModel m) => View("~/Views/Token/Result.cshtml", m);

    /// <summary>Mọi tham số truy vấn (giá trị đầu nếu trùng tên) — VNPay ký trên đúng bộ này.</summary>
    private List<KeyValuePair<string, string>> TruyVan()
        => Request.Query.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value.Count > 0 ? kv.Value[0] ?? "" : "")).ToList();
}
