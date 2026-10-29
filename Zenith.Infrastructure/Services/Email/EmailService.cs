using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Infrastructure.Services.Email;

/// <summary>
/// Implementation của IEmailService.
/// 🔧 (2026-08-25) Trước đây throw NotImplementedException — ForgotPassword flow không gửi được
/// email thật. Giờ dùng System.Net.Mail.SmtpClient (built-in .NET, KHÔNG cần thêm NuGet package
/// nào — an toàn với sandbox không truy cập được api.nuget.org). Đọc config Email:SmtpHost/
/// SmtpPort/Username/Password/FromName (xem appsettings.json — mặc định trỏ smtp.gmail.com:587,
/// cần App Password nếu dùng Gmail, không phải password thường).
/// Nếu Username/Password vẫn là "placeholder" (chưa cấu hình), log warning và bỏ qua thay vì
/// throw — không được làm sập luồng ForgotPassword/Register chỉ vì email chưa cấu hình.
/// </summary>
public class EmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration config, ILogger<EmailService> logger)
    {
        _config = config; _logger = logger;
    }

    private string SmtpHost => _config["Email:SmtpHost"] ?? "smtp.gmail.com";
    private int SmtpPort => int.TryParse(_config["Email:SmtpPort"], out var p) ? p : 587;
    private string Username => _config["Email:Username"] ?? string.Empty;
    private string Password => _config["Email:Password"] ?? string.Empty;
    private string FromName => _config["Email:FromName"] ?? "Zenith";

    /// <summary>
    /// Gửi email reset mật khẩu với link có token.
    /// ♻️ EduRAG ForgotPassword template.
    /// </summary>
    public async Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetLink, CancellationToken ct = default)
    {
        var subject = "Yêu cầu đặt lại mật khẩu - Zenith";
        var body = $@"
            <div style=""font-family:Arial,sans-serif;max-width:480px;margin:0 auto"">
                <h2>Xin chào {WebUtility.HtmlEncode(fullName)},</h2>
                <p>Chúng tôi nhận được yêu cầu đặt lại mật khẩu cho tài khoản Zenith của bạn.</p>
                <p>Nhấn vào link bên dưới để đặt lại mật khẩu (link hết hạn sau 1 giờ):</p>
                <p><a href=""{resetLink}"" style=""background:#4f46e5;color:#fff;padding:10px 20px;
                    border-radius:6px;text-decoration:none;display:inline-block"">Đặt lại mật khẩu</a></p>
                <p>Nếu bạn không yêu cầu điều này, hãy bỏ qua email này — mật khẩu của bạn vẫn an toàn.</p>
                <p style=""color:#888;font-size:12px"">Zenith - AI Learning Hub</p>
            </div>";

        await SendAsync(toEmail, subject, body, ct);
    }

    /// <summary>Gửi email chào mừng sau khi đăng ký thành công.</summary>
    public async Task SendWelcomeEmailAsync(string toEmail, string fullName, CancellationToken ct = default)
    {
        var subject = "Chào mừng đến với Zenith!";
        var body = $@"
            <div style=""font-family:Arial,sans-serif;max-width:480px;margin:0 auto"">
                <h2>Xin chào {WebUtility.HtmlEncode(fullName)},</h2>
                <p>Cảm ơn bạn đã đăng ký tài khoản Zenith - nền tảng học tập thông minh với AI.</p>
                <p>Hãy bắt đầu bằng cách tải lên tài liệu đầu tiên để AI giúp bạn tạo quiz, flashcard
                    và phân tích điểm yếu.</p>
                <p style=""color:#888;font-size:12px"">Zenith - AI Learning Hub</p>
            </div>";

        await SendAsync(toEmail, subject, body, ct);
    }

    /// <summary>
    /// Gửi mail qua SmtpClient. Bọc try/catch — lỗi gửi mail (SMTP chưa cấu hình, timeout, ...)
    /// chỉ log, KHÔNG throw ra ngoài, để không làm sập luồng nghiệp vụ chính (đăng ký / quên mật
    /// khẩu vẫn phải thành công dù email không gửi được).
    /// </summary>
    private async Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Username) || Username == "placeholder"
            || string.IsNullOrWhiteSpace(Password) || Password == "placeholder")
        {
            _logger.LogWarning("EmailService: Email:Username/Password chưa được cấu hình (còn là placeholder) — " +
                "bỏ qua gửi email tới {ToEmail}, chủ đề '{Subject}'. Cập nhật appsettings.json để bật gửi mail thật.",
                toEmail, subject);
            return;
        }

        try
        {
            using var client = new SmtpClient(SmtpHost, SmtpPort)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(Username, Password)
            };

            using var message = new MailMessage
            {
                From = new MailAddress(Username, FromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            message.To.Add(toEmail);

            // 🔧 (2026-10-29, đợt 33) GIỚI HẠN 20 GIÂY cho cả lượt gửi.
            // SmtpClient.Timeout chỉ áp cho Send() đồng bộ; SendMailAsync thì KHÔNG có hạn nào ngoài token truyền vào —
            // mà nơi gọi (quên mật khẩu) truyền CancellationToken.None. Khi cổng SMTP bị chặn (gói miễn phí của Render chặn
            // cổng 25/465/587), gói tin bị thả im lặng và hệ điều hành chờ ~2 phút mới bỏ cuộc: người dùng bấm "Gửi" rồi
            // nhìn trang quay hai phút. Hết 20 giây ⇒ ném OperationCanceledException, khối catch bên dưới ghi nhật ký.
            using var hetGio = CancellationTokenSource.CreateLinkedTokenSource(ct);
            hetGio.CancelAfter(TimeSpan.FromSeconds(20));
            await client.SendMailAsync(message, hetGio.Token);
            _logger.LogInformation("EmailService: đã gửi email tới {ToEmail}, chủ đề '{Subject}'", toEmail, subject);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "EmailService: gửi email tới {ToEmail} thất bại", toEmail);
        }
    }
}
