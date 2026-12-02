using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Auth;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Auth.Commands;

public class LoginCommand { public LoginDto Dto { get; set; } = null!; }

public class LoginCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IJwtService _jwt;
    private readonly IPasswordHasher _hasher;

    public LoginCommandHandler(IUnitOfWork uow, IJwtService jwt, IPasswordHasher hasher)
    {
        _uow = uow; _jwt = jwt; _hasher = hasher;
    }

    public async Task<Result<AuthResultDto>> HandleAsync(LoginCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;

        // 🔧 (2026-10-04, đợt 22) MỘT câu báo lỗi cho cả "sai email" lẫn "sai mật khẩu".
        //
        // Bản cũ trả "Email không tồn tại" và "Mật khẩu không đúng" riêng rẽ — tức ai cũng dò
        // được email nào đã đăng ký, chỉ bằng cách gõ thử. Trong khi đó trang Quên mật khẩu lại
        // cẩn thận nói "nếu email tồn tại…" để giấu đúng điều này: hai màn hình của cùng một
        // luồng, một bên giấu một bên khai.
        //
        // Kèm theo: chặn ô trống NGAY ĐÂY. Trình duyệt có `required`, nhưng một request gửi tay
        // thì không — MVC đổi ô trống thành null, và BCrypt.Verify(null, …) NÉM ngoại lệ ⇒ 500
        // thay vì một câu báo lỗi.
        const string saiThongTin = "Email hoặc mật khẩu không đúng";

        if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrEmpty(dto.Password))
            return Result<AuthResultDto>.Failure(saiThongTin, 401);

        var user = await _uow.Users.GetByEmailAsync(dto.Email.Trim(), ct);
        if (user == null || !_hasher.Verify(dto.Password, user.PasswordHash))
            return Result<AuthResultDto>.Failure(saiThongTin, 401);

        if (!user.IsActive)
            return Result<AuthResultDto>.Failure("Tài khoản đã bị khóa", 401);

        var accessToken  = _jwt.GenerateAccessToken(user);
        var refreshToken = _jwt.GenerateRefreshToken();
        // 🔧 (2026-11-25, đợt 45) CSDL chỉ giữ bản BĂM; token gốc chỉ đi vào cookie — xem TokenHash.
        user.RefreshToken       = TokenHash.Of(refreshToken);
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(AuthLimits.RefreshTokenDays);
        user.LastLogin          = DateTime.UtcNow;

        await _uow.Users.UpdateAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(user.Id, "Login", null, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<AuthResultDto>.Success(new AuthResultDto
        {
            UserId = user.Id, FullName = user.FullName, Email = user.Email,
            AvatarUrl = user.AvatarUrl, AccessToken = accessToken,
            RefreshToken = refreshToken, XpPoints = user.XpPoints, Level = Zenith.Domain.Common.LevelCalculator.CalculateLevel(user.XpPoints)
        }, "Đăng nhập thành công");
    }
}
