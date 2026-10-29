namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Interface cho email service.
/// ♻️ EduRAG: Giữ nguyên IEmailService contract, đổi namespace.
/// Implementation: SMTP hoặc SendGrid.
/// </summary>
public interface IEmailService
{
    /// <summary>Gửi email reset mật khẩu — ♻️ EduRAG ForgotPassword flow.</summary>
    Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetLink, CancellationToken ct = default);

    /// <summary>Gửi email chào mừng khi đăng ký thành công.</summary>
    Task SendWelcomeEmailAsync(string toEmail, string fullName, CancellationToken ct = default);
}
