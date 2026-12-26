using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Auth;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Auth.Commands;

public class RegisterCommand { public RegisterDto Dto { get; set; } = null!; }

public class RegisterCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IJwtService _jwt;
    private readonly IPasswordHasher _hasher;
    private readonly IEmailService _email;
    private readonly ILogger<RegisterCommandHandler> _logger;

    public RegisterCommandHandler(IUnitOfWork uow, IJwtService jwt, IPasswordHasher hasher, IEmailService email, ILogger<RegisterCommandHandler> logger)
    {
        _uow = uow; _jwt = jwt; _hasher = hasher; _email = email; _logger = logger;
    }

    public async Task<Result<AuthResultDto>> HandleAsync(RegisterCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;

        if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
            return Result<AuthResultDto>.ValidationError(new List<string> { "Email và mật khẩu không được để trống" });

        if (dto.Password != dto.ConfirmPassword)
            return Result<AuthResultDto>.ValidationError(new List<string> { "Mật khẩu xác nhận không khớp" });

        if (dto.Password.Length < AuthLimits.MinPasswordLength)
            return Result<AuthResultDto>.ValidationError(new List<string> { $"Mật khẩu phải có ít nhất {AuthLimits.MinPasswordLength} ký tự" });

        // 🔧 (2026-10-04, đợt 22) Chuẩn hoá và kiểm họ tên + email Ở MÁY CHỦ.
        //
        // Trước đây chỉ có thuộc tính HTML5 phía trình duyệt. Một request gửi tay để trống Họ tên
        // thì MVC bind thành null, cột FullName là NOT NULL ⇒ SaveChanges ném lỗi ⇒ trang 500.
        // Dài quá 128/256 ký tự cũng vỡ ở đúng chỗ đó. Và EmailExistsAsync từng được gọi với
        // chuỗi CHƯA cắt khoảng trắng trong khi bản lưu xuống thì đã cắt: " a@b.com" lọt qua
        // bước kiểm trùng rồi đụng chỉ mục duy nhất.
        var hoTen = (dto.FullName ?? string.Empty).Trim();
        var email = dto.Email.Trim().ToLower();

        if (hoTen.Length == 0)
            return Result<AuthResultDto>.ValidationError(new List<string> { "Họ tên không được để trống" });
        if (hoTen.Length > 128)
            return Result<AuthResultDto>.ValidationError(new List<string> { "Họ tên tối đa 128 ký tự" });
        // 🔧 (2026-12-24, đợt 63) Trước chỉ đòi có một dấu @ ở giữa, nên a@b@c.vn vẫn tạo được tài khoản — và không bao giờ nhận được
        // thư đặt lại mật khẩu. Luật nằm ở CredentialRules, dùng chung với đặt lại mật khẩu.
        if (!CredentialRules.LaEmail(email))
            return Result<AuthResultDto>.ValidationError(new List<string> { CredentialRules.EmailSai });
        if (CredentialRules.KiemMatKhau(dto.Password, email) is { } deDoan)
            return Result<AuthResultDto>.ValidationError(new List<string> { deDoan });

        if (await _uow.Users.EmailExistsAsync(email, ct))
            return Result<AuthResultDto>.Failure("Email đã được sử dụng", 400);

        var user = new User
        {
            FullName = hoTen,
            Email = email,
            PasswordHash = _hasher.Hash(dto.Password),
            IsActive = true,
            LastLogin = DateTime.UtcNow
        };

        var refreshToken = _jwt.GenerateRefreshToken();
        user.RefreshToken       = TokenHash.Of(refreshToken);   // 🔧 (đợt 45) lưu bản băm — xem TokenHash
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(AuthLimits.RefreshTokenDays);
        // 🔧 (đợt 63) SAU khi gán RefreshToken: access token mang dấu của chính phiên này (LoginSession).
        var accessToken = _jwt.GenerateAccessToken(user);

        await _uow.Users.AddAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(user.Id, "Register", null, ct);
        await _uow.SaveChangesAsync(ct);

        try
        {
            // 🆕 (2026-08-25) Gửi email chào mừng — không throw ra ngoài nếu SMTP lỗi/chưa cấu hình,
            // đăng ký vẫn phải thành công dù email không gửi được (EmailService tự nuốt lỗi rồi,
            // bọc thêm ở đây phòng lỗi DI/khác).
            await _email.SendWelcomeEmailAsync(user.Email, user.FullName, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "RegisterCommandHandler: gửi welcome email cho {Email} thất bại", user.Email);
        }

        return Result<AuthResultDto>.Success(new AuthResultDto
        {
            UserId = user.Id, FullName = user.FullName, Email = user.Email,
            AccessToken = accessToken, RefreshToken = refreshToken,
            XpPoints = 0, Level = 1
        }, "Đăng ký thành công");
    }
}
