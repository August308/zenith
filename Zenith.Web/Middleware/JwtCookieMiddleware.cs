using System.Text.Json;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Web.Helpers;

namespace Zenith.Web.Middleware;

/// <summary>
/// Chép JWT từ cookie HttpOnly vào tiêu đề Authorization để JwtBearer xác thực như thường —
/// và, từ đợt 22, TỰ LÀM MỚI access token khi nó hết hạn.
///
/// 🔧 (2026-10-04, đợt 22) VÌ SAO VIỆC LÀM MỚI CHUYỂN VỀ ĐÂY.
///
/// Trước đợt này việc làm mới do trình duyệt lo: zenith.js đặt setInterval 50 phút rồi gọi
/// /auth/refreshtoken. Cách đó hỏng ở ba chỗ cùng lúc:
///
///   1. Zenith là ứng dụng NHIỀU TRANG. Mỗi lần chuyển trang là bộ đếm 50 phút đếm lại từ 0.
///      Người đang học — tức đang bấm qua lại giữa tài liệu, quiz, thẻ — không bao giờ để một
///      trang mở đủ 50 phút, nên lời gọi làm mới KHÔNG BAO GIỜ chạy. Đúng phút 60 kể từ lúc
///      đăng nhập, cú bấm kế tiếp đưa họ về trang đăng nhập.
///   2. Nếu cú bấm đó là NỘP BÀI thì tệ hơn: máy chủ chuyển hướng về /auth/login kèm
///      returnUrl=/quiz/submit, đăng nhập xong trình duyệt GET vào một action chỉ nhận POST,
///      và toàn bộ đáp án đã mất.
///   3. Cookie access có hạn đúng bằng token (60 phút), nên tới lúc cần làm mới thì cookie đã
///      bị trình duyệt xoá — endpoint cũ lại đòi đúng cookie đó để biết ai đang hỏi.
///
/// Làm ở middleware thì cả ba biến mất: MỌI request (kể cả POST nộp bài, kể cả bước negotiate
/// của SignalR) đều tự mang theo cookie refresh, và được đổi lấy access token mới ngay trước khi
/// tới bước xác thực. Người dùng không thấy gì.
///
/// Đã LOẠI phương án "kéo dài access token lên 7 ngày cho xong": khi đó khoá một tài khoản hay
/// đặt lại mật khẩu không còn tác dụng trong 7 ngày, vì JWT tự chứng thực mà không hỏi CSDL.
/// </summary>
public class JwtCookieMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<JwtCookieMiddleware> _logger;

    /// <summary>
    /// Làm mới SỚM hơn hạn thật chừng này. JwtBearer chạy với ClockSkew = 0 (xem Program.cs), nên
    /// một token còn 2 giây ở đây có thể đã hết hạn khi tới bước xác thực ⇒ 401 dù vừa kiểm xong.
    /// </summary>
    private static readonly TimeSpan KhoangDem = TimeSpan.FromSeconds(60);

    public JwtCookieMiddleware(RequestDelegate next, IWebHostEnvironment env, ILogger<JwtCookieMiddleware> logger)
    {
        _next = next;
        _env = env;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Request.Cookies.TryGetValue(AuthCookies.AccessName, out var token);

        if (SapHetHan(token, DateTime.UtcNow)
            && context.Request.Cookies.TryGetValue(AuthCookies.RefreshName, out var refresh)
            && !string.IsNullOrEmpty(refresh))
        {
            token = await LamMoiAsync(context, refresh) ?? token;
        }

        if (!string.IsNullOrEmpty(token))
            context.Request.Headers["Authorization"] = $"Bearer {token}";

        await _next(context);
    }

    /// <summary>
    /// Đổi refresh token lấy access token mới. Trả null nếu không đổi được — khi đó request đi
    /// tiếp với token cũ (hoặc không có token) và nhận 401 / chuyển hướng như trước đợt này.
    /// </summary>
    private async Task<string?> LamMoiAsync(HttpContext context, string refresh)
    {
        try
        {
            // Handler là dịch vụ scoped (nó giữ IUnitOfWork), còn middleware sống suốt đời ứng
            // dụng ⇒ KHÔNG nhận qua hàm dựng được, phải lấy từ phạm vi của chính request này.
            var handler = context.RequestServices.GetRequiredService<RefreshTokenCommandHandler>();
            var kq = await handler.HandleAsync(
                new RefreshTokenCommand { RefreshToken = refresh }, context.RequestAborted);

            if (kq.IsSuccess && kq.Data != null)
            {
                AuthCookies.SetAccess(context.Response, !_env.IsDevelopment(), kq.Data.AccessToken);
                return kq.Data.AccessToken;
            }

            // Refresh token đã bị huỷ hoặc quá hạn: dọn cả hai cookie. Không dọn thì MỌI request
            // sau đó của trình duyệt này lại tốn một lượt truy vấn CSDL để nhận đúng câu từ chối.
            AuthCookies.Clear(context.Response);
            return null;
        }
        catch (Exception ex)
        {
            // CSDL trục trặc: KHÔNG được làm hỏng request. Trang công khai (trang chủ, đăng nhập)
            // vẫn phải mở được; trang cần đăng nhập thì tự nhận 401 ở bước sau.
            _logger.LogWarning(ex, "Không làm mới được access token — request đi tiếp không có phiên");
            return null;
        }
    }

    /// <summary>
    /// true khi KHÔNG có token dùng được: không có cookie, token hỏng, hoặc sắp/đã hết hạn.
    ///
    /// Chỉ ĐỌC trường exp, không kiểm chữ ký — việc đó là của JwtBearer ngay phía sau. Ở đây chỉ
    /// cần biết "có nên đi đổi token mới không"; một token giả mạo có exp xa thì lọt qua hàm này
    /// rồi bị JwtBearer từ chối, đúng như khi chưa có hàm này. Tự giải mã phần giữa bằng thư viện
    /// chuẩn thay vì kéo JwtSecurityTokenHandler vào tầng Web chỉ để đọc một con số.
    /// </summary>
    internal static bool SapHetHan(string? token, DateTime bayGioUtc)
    {
        if (string.IsNullOrEmpty(token)) return true;

        var phan = token.Split('.');
        if (phan.Length != 3) return true;

        try
        {
            // JWT dùng base64url KHÔNG đệm; Convert.FromBase64String đòi base64 thường CÓ đệm.
            var b64 = phan[1].Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');

            using var doc = JsonDocument.Parse(Convert.FromBase64String(b64));
            if (!doc.RootElement.TryGetProperty("exp", out var exp) || !exp.TryGetInt64(out var giay))
                return true;

            var hetHan = DateTimeOffset.FromUnixTimeSeconds(giay).UtcDateTime;
            return hetHan - bayGioUtc <= KhoangDem;
        }
        catch (Exception)
        {
            // Base64 hỏng hoặc không phải JSON: coi như không có token.
            return true;
        }
    }
}
