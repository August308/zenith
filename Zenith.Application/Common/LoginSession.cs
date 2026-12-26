using System.Collections.Concurrent;

namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) MÃ ĐĂNG NHẬP (JWT) CÒN HIỆU LỰC KHÔNG.
///
/// JWT tự chứng thực bằng chữ ký nên máy chủ không "thu hồi" được: đăng xuất hoặc đặt lại mật khẩu xong, bản JWT đã bị chép đi vẫn
/// dùng được tới khi hết hạn (60 phút). Ở đây mỗi JWT mang thêm hai dấu, và mỗi yêu cầu được đối chiếu với dòng Users — dòng đó
/// vốn đã được nạp ở ZenithControllerBase nên không tốn thêm câu SQL nào, và không cần thêm cột:
///   • PasswordClaim — dấu của mật khẩu lúc phát mã. Đổi mật khẩu ⇒ mọi mã cũ chết vĩnh viễn, kể cả sau khi đăng nhập lại.
///   • SessionClaim — dấu của phiên (suy từ refresh token). Đăng xuất ⇒ Users.RefreshToken = null ⇒ mã của phiên đó chết.
/// Đăng xuất rồi đăng nhập lại thì RefreshToken lại có giá trị, nên dấu của phiên vừa đóng còn được ghi vào
/// <see cref="ClosedSessions"/> cho tới khi mã cuối cùng của nó hết hạn.
///
/// Cố ý KHÔNG từ chối khi dấu phiên khác phiên hiện tại: Users chỉ giữ MỘT refresh token, nên đăng nhập ở máy thứ hai sẽ đá máy
/// thứ nhất ra ngay giữa bài đang làm. Phiên cũ đó vẫn tự hết như trước đợt này (không làm mới được nữa).
/// </summary>
public static class LoginSession
{
    public const string SessionClaim = "zsid";
    public const string PasswordClaim = "zpv";

    /// <summary>Dấu phiên, suy từ giá trị đang lưu ở Users.RefreshToken (bản băm). Null khi không có phiên nào mở.</summary>
    public static string? SessionIdOf(string? refreshTokenHash)
        => string.IsNullOrEmpty(refreshTokenHash) ? null : TokenHash.Of(refreshTokenHash)[..16];

    public static string PasswordStampOf(string? passwordHash) => TokenHash.Of(passwordHash is { Length: > 0 } h ? h : "-")[..16];

    public static bool IsAlive(string? sessionClaim, string? passwordClaim, string? refreshTokenHash, string? passwordHash, ClosedSessions closed)
    {
        if (passwordClaim is not null && passwordClaim != PasswordStampOf(passwordHash)) return false;
        // Mã phát trước khi có tính năng này: không mang dấu, tự hết trong tối đa 60 phút sau khi triển khai.
        if (string.IsNullOrEmpty(sessionClaim)) return true;
        return !string.IsNullOrEmpty(refreshTokenHash) && !closed.Contains(sessionClaim);
    }
}

/// <summary>
/// Dấu của các phiên vừa đăng xuất, giữ trong bộ nhớ tới khi JWT cuối cùng của phiên hết hạn. Mất khi máy chủ khởi động lại — khi đó
/// Users.RefreshToken = null vẫn chặn được; chỉ hở trường hợp hẹp "đăng xuất, đăng nhập lại, máy chủ khởi động lại, tất cả trong 60
/// phút". Đăng ký Singleton.
/// </summary>
public sealed class ClosedSessions
{
    private readonly ConcurrentDictionary<string, DateTime> _ds = new(StringComparer.Ordinal);

    public void Add(string sessionId, DateTime expiresUtc)
    {
        var bay = DateTime.UtcNow;
        foreach (var (k, han) in _ds) if (han <= bay) _ds.TryRemove(k, out _);
        _ds[sessionId] = expiresUtc;
    }

    public bool Contains(string sessionId) => _ds.TryGetValue(sessionId, out var han) && han > DateTime.UtcNow;
}
