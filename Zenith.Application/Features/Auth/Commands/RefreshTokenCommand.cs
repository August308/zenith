using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Auth;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Auth.Commands;

/// <summary>
/// Các con số của luồng xác thực — đặt MỘT chỗ.
///
/// 🔧 (2026-10-04, đợt 22) Trước đợt này "7 ngày" bị ghi cứng ở ba handler (đăng ký, đăng nhập,
/// làm mới) còn "8 ký tự" chỉ có ở đăng ký — nên đặt lại mật khẩu KHÔNG kiểm độ dài ở máy chủ
/// (chỉ có minlength phía trình duyệt, gỡ được bằng DevTools) và ai đó đổi một nơi thì hai nơi
/// kia lặng lẽ lệch. Khoá "Jwt:RefreshExpiryDays" trong appsettings chưa bao giờ được đọc; để
/// tránh một thiết lập trông như có tác dụng mà không có, con số nằm ở đây.
/// </summary>
public static class AuthLimits
{
    /// <summary>Số ngày một lần đăng nhập còn dùng được trước khi phải đăng nhập lại.</summary>
    public const int RefreshTokenDays = 7;

    /// <summary>Độ dài mật khẩu tối thiểu — dùng chung cho đăng ký và đặt lại mật khẩu.</summary>
    public const int MinPasswordLength = 8;
}

/// <summary>🆕 Cấp access token mới khi cái cũ hết hạn — EduRAG không có luồng này.</summary>
public class RefreshTokenCommand
{
    /// <summary>
    /// Không còn được dùng để tìm người dùng (xem chú thích ở handler). Giữ lại thuộc tính để
    /// nơi gọi cũ không gãy.
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
}

public class RefreshTokenCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IJwtService _jwt;

    public RefreshTokenCommandHandler(IUnitOfWork uow, IJwtService jwt) { _uow = uow; _jwt = jwt; }

    /// <summary>
    /// 🔧 (2026-10-04, đợt 22) VIẾT LẠI — bản cũ làm phiên đăng nhập chết ở phút 60 và làm người
    /// mở hai tab bị đăng xuất. Ba thay đổi, mỗi cái vá một lỗ:
    ///
    /// ① TÌM NGƯỜI DÙNG THEO REFRESH TOKEN, không theo access token đã hết hạn.
    ///   Bản cũ đọc userId từ access token cũ. Nhưng cookie zenith_access có hạn đúng bằng hạn
    ///   của token (60 phút), nên tới lúc cần làm mới thì trình duyệt ĐÃ XOÁ cookie đó — không
    ///   còn gì để đọc, và refresh token 7 ngày thành vô dụng. Refresh token là 64 byte ngẫu
    ///   nhiên, tự nó đủ để định danh.
    ///
    /// ② KHÔNG XOAY refresh token ở mỗi lần làm mới.
    ///   Bản cũ đổi refresh token mỗi lần. Hai tab (hoặc hai request song song của cùng một
    ///   trang) cùng làm mới thì cái tới sau cầm token vừa bị đổi ⇒ 401 ⇒ bị đá về đăng nhập.
    ///   Tệ hơn, User có RowVersion nên lượt ghi thứ hai ném DbUpdateConcurrencyException ⇒ 500.
    ///   Đã LOẠI phương án "xoay nhưng cho token cũ sống thêm 30 giây": cần thêm cột + migration
    ///   viết tay, đổi lại một lợi ích mà bản cũ cũng không có (nó không hề phát hiện token bị
    ///   dùng lại). Token vẫn bị huỷ khi đăng xuất, đặt lại mật khẩu, hoặc đăng nhập lại.
    ///
    /// ③ KHÔNG GHI gì xuống CSDL.
    ///   Vì không xoay nên không có gì để lưu ⇒ làm mới bao nhiêu lần song song cũng không
    ///   đụng RowVersion. Hệ quả chấp nhận: hạn 7 ngày tính từ lúc ĐĂNG NHẬP, không trượt theo
    ///   lần dùng cuối.
    ///
    /// Thêm: tài khoản bị khoá không làm mới được — bản cũ thiếu bước này, nên người bị khoá
    /// vẫn giữ được phiên cho tới khi ZenithControllerBase chặn ở tầng controller (hub thì không
    /// đi qua tầng đó).
    /// </summary>
    public async Task<Result<AuthResultDto>> HandleAsync(RefreshTokenCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken))
            return Result<AuthResultDto>.Unauthorized("Không tìm thấy phiên đăng nhập");

        // 🔧 (2026-11-25, đợt 45) Tra theo BẢN BĂM — CSDL không còn giữ token gốc (xem TokenHash).
        var user = await _uow.Users.GetByRefreshTokenAsync(TokenHash.Of(command.RefreshToken), ct);
        if (user == null
            || user.RefreshTokenExpiry == null
            || user.RefreshTokenExpiry < DateTime.UtcNow)
        {
            return Result<AuthResultDto>.Unauthorized("Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại");
        }

        if (!user.IsActive)
            return Result<AuthResultDto>.Unauthorized("Tài khoản đã bị khóa");

        var newAccessToken = _jwt.GenerateAccessToken(user);

        return Result<AuthResultDto>.Success(new AuthResultDto
        {
            UserId = user.Id, FullName = user.FullName, Email = user.Email,
            AvatarUrl = user.AvatarUrl, AccessToken = newAccessToken,
            RefreshToken = command.RefreshToken, XpPoints = user.XpPoints, Level = Zenith.Domain.Common.LevelCalculator.CalculateLevel(user.XpPoints)
        }, "Token đã được làm mới");
    }
}
