using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Auth;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Domain.Interfaces;
using Zenith.Web.Helpers;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🔧 (2026-08-25) Trước đây ForgotPassword/ResetPassword POST là no-op (chỉ return View(dto)) dù
/// handler HandleForgotAsync/HandleResetAsync đã hoạt động — giờ gọi thật. Thêm RefreshToken()
/// endpoint để zenith.js có thể auto-refresh access token trước khi hết hạn (60 phút, xem
/// Jwt:AccessExpiryMinutes) mà không bắt user đăng nhập lại.
/// </summary>
public class AuthController : Controller
{
    private readonly RegisterCommandHandler _register;
    private readonly LoginCommandHandler _login;
    private readonly ForgotPasswordCommandHandler _forgotPassword;
    private readonly IWebHostEnvironment _env;
    private readonly IUnitOfWork _uow;
    private readonly IConfiguration _config;   // 🆕 (2026-10-29, đợt 33) Auth:AllowRegistration, App:PublicBaseUrl
    private readonly ClosedSessions _phienDaDong;   // 🆕 (đợt 63) xem LoginSession

    public AuthController(
        RegisterCommandHandler register,
        LoginCommandHandler login,
        ForgotPasswordCommandHandler forgotPassword,
        IWebHostEnvironment env,
        IUnitOfWork uow,
        IConfiguration config,
        ClosedSessions phienDaDong)
    {
        _register = register;
        _login = login;
        _forgotPassword = forgotPassword;
        _env = env;
        _uow = uow;
        _config = config;
        _phienDaDong = phienDaDong;
    }

    /// <summary>
    /// 🆕 (2026-10-29, đợt 33) CÔNG TẮC ĐĂNG KÝ — "Auth:AllowRegistration" (mặc định BẬT, chỉ "false" mới tắt).
    ///
    /// Vì sao cần khi đưa lên mạng: khoá OpenRouter là tiền nạp trước. Ai biết địa chỉ trang cũng tự tạo được tài khoản,
    /// và mỗi tài khoản có 200 lượt AI/ngày — vài tài khoản lạ là đủ đốt hết số dư ngay trước buổi bảo vệ. Tạo xong tài
    /// khoản cho hội đồng/bạn bè thì tắt công tắc này trên Render (không cần build lại). Admin vẫn tạo/nâng quyền như cũ.
    /// </summary>
    private bool DangKyMo => !string.Equals(_config["Auth:AllowRegistration"], "false", StringComparison.OrdinalIgnoreCase);

    [HttpGet]
    public IActionResult Register()
    {
        ViewBag.RegistrationClosed = !DangKyMo;
        return View(new RegisterDto());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]   // 🆕 (2026-08-29) NF-S-05 — chống dò mật khẩu / spam
    public async Task<IActionResult> Register(RegisterDto dto)
    {
        // Chặn cả ở POST: nút bị vô hiệu chỉ là giao diện, gửi biểu mẫu tự dựng vẫn tới được đây.
        if (!DangKyMo)
        {
            ViewBag.RegistrationClosed = true;
            return View(dto);
        }
        var result = await _register.HandleAsync(new RegisterCommand { Dto = dto });
        if (!result.IsSuccess)
        {
            foreach (var err in result.Errors)
                ModelState.AddModelError("", err);
            if (result.Errors.Count == 0)
                ModelState.AddModelError("", result.Message);
            return View(dto);
        }
        SetAuthCookies(result.Data!.AccessToken, result.Data.RefreshToken);
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        return View(new LoginDto());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]   // 🆕 (2026-08-29) NF-S-05 — chống dò mật khẩu / spam
    public async Task<IActionResult> Login(LoginDto dto, string? returnUrl = null)
    {
        var result = await _login.HandleAsync(new LoginCommand { Dto = dto });
        if (!result.IsSuccess)
        {
            ModelState.AddModelError("", result.Message);
            return View(dto);
        }
        SetAuthCookies(result.Data!.AccessToken, result.Data.RefreshToken);
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);
        return RedirectToAction("Index", "Dashboard");
    }

    /// <summary>
    /// 🔧 (2026-09-18) Đăng xuất phải HUỶ refresh token Ở MÁY CHỦ, không chỉ xoá cookie.
    ///
    /// Bản cũ chỉ xoá hai cookie, còn User.RefreshToken vẫn nằm nguyên trong cơ sở dữ liệu và
    /// còn hạn 7 ngày. Ai đã lấy được nó (máy phòng máy, máy mượn) vẫn đổi được lấy access
    /// token mới qua /auth/refresh — tức là nút "Đăng xuất" không thật sự đăng xuất.
    ///
    /// Bỏ luôn [HttpGet]: một thẻ &lt;img src="/auth/logout"&gt; trên trang lạ cũng đăng xuất
    /// được người dùng. Form trong _Layout đã POST kèm token chống CSRF từ trước.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (Guid.TryParse(raw, out var userId))
        {
            // 🔧 (2026-12-24, đợt 63) Đóng cả access token, không chỉ refresh token — trước đây bản JWT cũ còn dùng được tới 60 phút.
            // Giữ dấu phiên tới lúc mã cuối cùng của nó hết hạn (một mã có thể vừa được phát ngay trước khi bấm Đăng xuất).
            var maPhien = User.FindFirst(LoginSession.SessionClaim)?.Value;
            if (maPhien != null)
                _phienDaDong.Add(maPhien, DateTime.UtcNow.AddMinutes(int.TryParse(_config["Jwt:ExpiryMinutes"], out var phut) ? phut : 60));

            var user = await _uow.Users.GetByIdAsync(userId, ct);
            // Phiên đang mở trong CSDL có thể là của MÁY KHÁC (đăng nhập sau máy này) — khi đó không đụng tới nó.
            if (user != null && (maPhien == null || maPhien == LoginSession.SessionIdOf(user.RefreshToken)))
            {
                user.RefreshToken = null;
                user.RefreshTokenExpiry = null;
                await _uow.Users.UpdateAsync(user, ct);
                await _uow.SaveChangesAsync(ct);
            }
        }

        AuthCookies.Clear(Response);
        return RedirectToAction("Login");
    }

    [HttpGet]
    public IActionResult ForgotPassword() => View(new ForgotPasswordDto());

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]   // 🆕 (2026-08-29) NF-S-05 — chống dò mật khẩu / spam
    public async Task<IActionResult> ForgotPassword(ForgotPasswordDto dto)
    {
        if (!string.IsNullOrWhiteSpace(dto.Email))
        {
            // 🔧 (2026-10-29, đợt 33) Địa chỉ trong thư đặt lại mật khẩu lấy từ CẤU HÌNH khi có ("App:PublicBaseUrl").
            // Dựng từ Request.Host như trước nghĩa là tin tiêu đề Host do người gửi yêu cầu tự đặt: kẻ xấu xin đặt lại mật
            // khẩu cho email của nạn nhân kèm Host giả ⇒ thư THẬT của Zenith chứa đường dẫn sang máy chủ của kẻ xấu, nạn
            // nhân bấm vào là nộp mã đặt lại (password reset poisoning). Thứ tự: App:PublicBaseUrl (tên miền riêng nếu có)
            // → RENDER_EXTERNAL_URL (Render tự đặt, dạng https://ten-dich-vu.onrender.com) → cách cũ khi chạy trên máy cá
            // nhân, nơi không có ai ở giữa để giả tiêu đề Host.
            var cauHinh = _config["App:PublicBaseUrl"];
            if (string.IsNullOrWhiteSpace(cauHinh)) cauHinh = _config["RENDER_EXTERNAL_URL"];
            var baseUrl = !string.IsNullOrWhiteSpace(cauHinh) ? cauHinh.TrimEnd('/') : $"{Request.Scheme}://{Request.Host}";
            await _forgotPassword.HandleForgotAsync(new ForgotPasswordCommand { Email = dto.Email, BaseUrl = baseUrl });
        }
        // Luôn báo "đã gửi" bất kể email có tồn tại hay không - bảo mật (không lộ email nào đã đăng ký).
        // 🔧 View (ForgotPassword.cshtml) đọc TempData["EmailSent"], không phải ViewBag.Sent (bug cũ).
        TempData["EmailSent"] = true;
        return View();
    }

    [HttpGet]
    public IActionResult ResetPassword(string token)
    {
        // 🔧 (2026-10-04, đợt 22) View("ResetPassword", token) — GHI RÕ TÊN VIEW.
        //
        // Bản cũ viết `return View(token)`. Vì token là string, C# chọn overload
        // View(string viewName) chứ KHÔNG phải View(object model): MVC đi tìm một view tên là
        // chính chuỗi token ("3f9a…"), không thấy, ném InvalidOperationException ⇒ trang 500.
        // Tức là bấm vào link trong email đặt lại mật khẩu thì KHÔNG BAO GIỜ mở được form.
        // Lỗi sống lâu vì dịch vụ email chưa từng được cấu hình nên chưa ai bấm link thật.
        // Bốn chỗ trong tệp này cùng dính; cả bốn đã đổi.
        ViewBag.Token = token;
        return View("ResetPassword", token);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]   // 🆕 (2026-08-29) NF-S-05 — chống dò mật khẩu / spam
    public async Task<IActionResult> ResetPassword(ResetPasswordDto dto)
    {
        if (dto.NewPassword != dto.ConfirmPassword)
        {
            TempData["Error"] = "Mật khẩu xác nhận không khớp";
            ViewBag.Token = dto.Token;
            return View("ResetPassword", dto.Token);
        }

        var result = await _forgotPassword.HandleResetAsync(new ResetPasswordCommand { Token = dto.Token, NewPassword = dto.NewPassword });
        if (!result.IsSuccess)
        {
            TempData["Error"] = result.Message;
            ViewBag.Token = dto.Token;
            return View("ResetPassword", dto.Token);
        }

        ViewBag.Success = true;
        return View("ResetPassword", dto.Token);
    }

    // 🔧 (2026-10-04, đợt 22) ĐÃ BỎ action RefreshToken (POST /auth/refreshtoken).
    //
    // Việc làm mới access token nay nằm ở JwtCookieMiddleware và chạy cho MỌI request, nên
    // không còn ai gọi endpoint này — zenith.js cũng đã bỏ bộ hẹn giờ 50 phút. Vì sao phải
    // chuyển: xem chú thích đầu JwtCookieMiddleware (phiên chết ở phút 60, mất bài đang nộp).
    // Giữ lại một endpoint không ai gọi là giữ một cửa vào xác thực không ai kiểm thử.

    /// <summary>
    /// Đặt hai cookie đăng nhập. Tuỳ chọn cookie (HttpOnly, SameSite, Secure) nằm ở AuthCookies
    /// để dùng chung với JwtCookieMiddleware — xem lý do ở đó.
    /// </summary>
    private void SetAuthCookies(string accessToken, string refreshToken)
        => AuthCookies.Set(Response, !_env.IsDevelopment(), accessToken, refreshToken, AuthLimits.RefreshTokenDays);
}
