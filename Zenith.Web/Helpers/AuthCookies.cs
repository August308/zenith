using Microsoft.AspNetCore.Http;

namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-10-04, đợt 22) Một chỗ duy nhất đặt và xoá hai cookie đăng nhập.
///
/// Vì sao tách ra: từ đợt này có HAI nơi phát cookie — AuthController (đăng nhập, đăng ký) và
/// JwtCookieMiddleware (tự làm mới access token). Để mỗi nơi tự dựng CookieOptions thì sớm muộn
/// một bên đổi SameSite hay Secure mà bên kia không đổi, và triệu chứng là "đăng nhập được nhưng
/// 60 phút sau thì cookie mới bị trình duyệt từ chối" — loại lỗi chỉ lộ ra sau một giờ dùng.
/// </summary>
public static class AuthCookies
{
    public const string AccessName  = "zenith_access";
    public const string RefreshName = "zenith_refresh";

    /// <summary>
    /// HttpOnly: JavaScript không đọc được ⇒ XSS không lấy được token.
    /// SameSite=Strict: request từ trang khác không mang cookie theo ⇒ lớp chắn CSRF thứ nhất.
    /// Secure theo môi trường: bật cứng thì máy dev chạy http://localhost không đăng nhập được;
    /// tắt cứng thì ngoài máy dev cookie đi cả qua HTTP trong khi HSTS đang bật — mâu thuẫn.
    /// </summary>
    private static CookieOptions TuyChon(bool dungHttps, DateTimeOffset hetHan) => new()
    {
        HttpOnly = true,
        Secure   = dungHttps,
        SameSite = SameSiteMode.Strict,
        Expires  = hetHan
    };

    /// <summary>Đặt cả hai cookie — dùng khi đăng nhập / đăng ký.</summary>
    public static void Set(HttpResponse response, bool dungHttps, string accessToken, string refreshToken, int refreshDays)
    {
        SetAccess(response, dungHttps, accessToken);
        response.Cookies.Append(RefreshName, refreshToken,
            TuyChon(dungHttps, DateTimeOffset.UtcNow.AddDays(refreshDays)));
    }

    /// <summary>
    /// Chỉ đặt lại cookie access — dùng khi tự làm mới. KHÔNG đụng cookie refresh: làm mới không
    /// xoay refresh token (xem RefreshTokenCommandHandler), và ghi lại nó với hạn "7 ngày kể từ
    /// bây giờ" sẽ làm cookie sống lâu hơn chính token trong CSDL.
    /// </summary>
    public static void SetAccess(HttpResponse response, bool dungHttps, string accessToken)
        => response.Cookies.Append(AccessName, accessToken,
            TuyChon(dungHttps, DateTimeOffset.UtcNow.AddHours(1)));

    public static void Clear(HttpResponse response)
    {
        response.Cookies.Delete(AccessName);
        response.Cookies.Delete(RefreshName);
    }
}
