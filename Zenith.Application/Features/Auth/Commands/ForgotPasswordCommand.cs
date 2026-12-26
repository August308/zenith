using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Auth.Commands;

/// <summary>🔧 (2026-08-25) Thêm BaseUrl để build được resetLink đầy đủ (vd https://host/auth/resetpassword?token=...).</summary>
public class ForgotPasswordCommand
{
    public string Email { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
}
public class ResetPasswordCommand
{
    public string Token { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public class ForgotPasswordCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _hasher;
    private readonly IEmailService _email;
    private readonly ILogger<ForgotPasswordCommandHandler> _logger;

    public ForgotPasswordCommandHandler(IUnitOfWork uow, IPasswordHasher hasher, IEmailService email, ILogger<ForgotPasswordCommandHandler> logger)
    {
        _uow = uow; _hasher = hasher; _email = email; _logger = logger;
    }

    /// <summary>
    /// 🔧 (2026-08-25) Trước đây tạo PasswordResetToken nhưng KHÔNG BAO GIỜ gửi email — user
    /// không có cách nào lấy được token để reset mật khẩu. Giờ gọi IEmailService.SendPasswordResetEmailAsync
    /// sau khi lưu token. Vẫn giữ nguyên security pattern: luôn trả Success chung chung dù email
    /// có tồn tại hay không (tránh lộ thông tin email nào đã đăng ký), và nếu gửi mail lỗi (SMTP
    /// down, ...) cũng không được để lộ ra ngoài luồng nghiệp vụ — bọc try/catch riêng ở đây nữa
    /// dù EmailService tự nó đã nuốt lỗi, phòng trường hợp exception khác (vd IEmailService DI lỗi).
    /// </summary>
    public async Task<Result<string>> HandleForgotAsync(ForgotPasswordCommand command, CancellationToken ct = default)
    {
        // Không báo email không tồn tại - bảo mật
        var user = await _uow.Users.GetByEmailAsync(command.Email, ct);
        if (user == null) return Result<string>.Success("Nếu email tồn tại, link reset đã được gửi");

        // 🔧 (2026-11-25, đợt 45) Token gốc chỉ nằm trong link gửi qua email; CSDL giữ bản BĂM (xem TokenHash). Sinh
        // bằng RandomNumberGenerator thay cho Guid.NewGuid — đây là chìa khoá đổi mật khẩu.
        var tokenGoc = TokenHash.NewResetToken();
        user.PasswordResetToken = TokenHash.Of(tokenGoc);
        user.PasswordResetTokenExpiry = DateTime.UtcNow.AddHours(1);
        await _uow.Users.UpdateAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        try
        {
            var baseUrl = string.IsNullOrWhiteSpace(command.BaseUrl) ? string.Empty : command.BaseUrl.TrimEnd('/');
            // 🔧 (2026-08-25) FIX BUG NGHIÊM TRỌNG: action thật tên "ResetPassword" (viết liền,
            // không dấu gạch ngang) — link "/auth/reset-password" cũ 404 ngay khi user bấm link
            // trong email, nghĩa là toàn bộ luồng quên mật khẩu KHÔNG THỂ dùng được dù backend
            // (HandleForgotAsync/HandleResetAsync) đã đúng 100%.
            var resetLink = $"{baseUrl}/auth/resetpassword?token={tokenGoc}";
            await _email.SendPasswordResetEmailAsync(user.Email, user.FullName, resetLink, ct);
        }
        catch (Exception ex)
        {
            // Không throw ra ngoài - reset token đã lưu thành công, chỉ email là phụ.
            _logger.LogError(ex, "ForgotPasswordCommandHandler: gửi email reset cho {Email} thất bại", user.Email);
        }

        return Result<string>.Success("Nếu email tồn tại, link reset đã được gửi");
    }

    public async Task<Result<string>> HandleResetAsync(ResetPasswordCommand command, CancellationToken ct = default)
    {
        // 🔧 (2026-10-04, đợt 22) Kiểm độ dài mật khẩu Ở MÁY CHỦ, cùng một con số với đăng ký.
        //
        // Bản cũ không kiểm gì: trang có minlength="8" nhưng đó là của trình duyệt. Gửi tay một
        // request là đặt được mật khẩu 1 ký tự — hoặc RỖNG — cho tài khoản, trong khi đăng ký thì
        // đòi 8. Kiểm TRƯỚC khi tra token để một request hỏng không tốn lượt truy vấn nào.
        if (string.IsNullOrEmpty(command.NewPassword) || command.NewPassword.Length < AuthLimits.MinPasswordLength)
            return Result<string>.Failure($"Mật khẩu phải có ít nhất {AuthLimits.MinPasswordLength} ký tự", 400);
        if (CredentialRules.KiemMatKhau(command.NewPassword) is { } deDoan)      // 🆕 (đợt 63) cùng luật với đăng ký
            return Result<string>.Failure(deDoan, 400);
        if (string.IsNullOrWhiteSpace(command.Token))
            return Result<string>.Failure("Token không hợp lệ hoặc đã hết hạn", 400);

        var user = await _uow.Users.GetByResetTokenAsync(TokenHash.Of(command.Token.Trim()), ct);   // 🔧 (đợt 45) tra theo bản băm
        if (user == null) return Result<string>.Failure("Token không hợp lệ hoặc đã hết hạn");

        if (CredentialRules.KiemMatKhau(command.NewPassword, user.Email) is { } trungEmail)
            return Result<string>.Failure(trungEmail, 400);

        user.PasswordHash = _hasher.Hash(command.NewPassword);
        user.PasswordResetToken = null;
        user.PasswordResetTokenExpiry = null;

        // 🔧 (2026-10-04, đợt 22) HUỶ phiên đang mở. Người ta đặt lại mật khẩu thường vì nghi
        // tài khoản bị lộ; bản cũ đổi mật khẩu xong thì refresh token cũ VẪN dùng được tới 7
        // ngày — kẻ đang giữ phiên không mất gì cả.
        // 🔧 (2026-12-24, đợt 63) Access token cũ cũng chết NGAY, không còn 60 phút: nó mang dấu của mật khẩu cũ — xem LoginSession.
        user.RefreshToken = null;
        user.RefreshTokenExpiry = null;

        await _uow.Users.UpdateAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<string>.Success("Đặt lại mật khẩu thành công");
    }
}
