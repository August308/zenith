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

    /// <summary>
    /// 🆕 (đợt 63) Bản băm BCrypt của một chuỗi ngẫu nhiên không ai biết, cùng số vòng (12) với mật khẩu thật. Không phải bí mật: không
    /// tài khoản nào dùng nó, và kết quả so khớp bị bỏ qua khi không có tài khoản. Đổi số vòng trong PasswordHasher thì sinh lại chuỗi này
    /// (test HoiQuyDot63DangNhapTests đỏ nếu quên).
    /// </summary>
    private const string BamGia = "$2a$12$lFobsPw1wdvGIEmIYoeyXehiglB.TUK8WWZ2o7YOBx1Rey1Ivin9u";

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

        // 🔧 (2026-12-24, đợt 63) Email không có thì vẫn băm một lần với BamGia. BCrypt chậm cố ý (~0,25 giây); bỏ qua nó khi không
        // tìm thấy tài khoản thì câu trả lời về sau 2 ms thay vì 270 ms — đo thời gian là biết email nào đã đăng ký, dù câu báo lỗi giống hệt.
        var user = await _uow.Users.GetByEmailAsync(dto.Email.Trim(), ct);
        var dungMatKhau = _hasher.Verify(dto.Password, user?.PasswordHash ?? BamGia);
        if (user == null || !dungMatKhau)
            return Result<AuthResultDto>.Failure(saiThongTin, 401);

        if (!user.IsActive)
            return Result<AuthResultDto>.Failure("Tài khoản đã bị khóa", 401);

        var refreshToken = _jwt.GenerateRefreshToken();
        // 🔧 (2026-11-25, đợt 45) CSDL chỉ giữ bản BĂM; token gốc chỉ đi vào cookie — xem TokenHash.
        user.RefreshToken       = TokenHash.Of(refreshToken);
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(AuthLimits.RefreshTokenDays);
        user.LastLogin          = DateTime.UtcNow;
        // 🔧 (đợt 63) SAU khi gán RefreshToken: access token mang dấu của chính phiên này (LoginSession).
        var accessToken = _jwt.GenerateAccessToken(user);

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
