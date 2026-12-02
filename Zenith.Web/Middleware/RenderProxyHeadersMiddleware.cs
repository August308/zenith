using System.Net;

namespace Zenith.Web.Middleware;

/// <summary>
/// 🆕 (2026-10-29, đợt 33) LẤY ĐỊA CHỈ THẬT CỦA NGƯỜI DÙNG khi Zenith chạy sau proxy của Render. Bật bằng cấu hình
/// "Proxy:TrustCloudflareHeaders" = true (đặt sẵn trong render.yaml); máy cá nhân không bật nên không đổi gì.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trên Render, yêu cầu đi: trình duyệt → Cloudflare → proxy của Render → Zenith. Zenith chỉ "thấy" địa chỉ nội bộ của
/// proxy cuối (10.x.x.x), giống hệt nhau cho MỌI người dùng. Hệ quả cụ thể trong dự án này: chính sách giới hạn "auth"
/// (Program.cs) chia 10 lần đăng nhập/đăng ký mỗi phút THEO ĐỊA CHỈ IP ⇒ cả thế giới dùng chung 10 lần/phút — một người
/// gõ sai mật khẩu vài lần là người khác nhận "Bạn thao tác hơi nhanh" khi đăng nhập.
///
/// ━━ VÌ SAO KHÔNG DÙNG X-Forwarded-For + UseForwardedHeaders CÓ SẴN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Proxy của Render NỐI THÊM vào X-Forwarded-For chứ không xoá giá trị người dùng tự gửi, và chuỗi có hai chặng
/// (Cloudflare rồi Render): lấy giá trị cuối thì ra địa chỉ máy chủ Cloudflare (nhiều người chung một), lấy giá trị đầu
/// thì kẻ xấu tự điền gì cũng được — đổi IP giả mỗi lần là vượt mọi giới hạn. True-Client-IP / CF-Connecting-IP do chính
/// Cloudflare đặt và GHI ĐÈ lên mọi giá trị người dùng gửi, nên tin được — với điều kiện yêu cầu thật sự đi qua Cloudflare,
/// đúng với tên miền *.onrender.com. (Tham khảo: bài "Why does request.remote_ip work on Heroku but not Render?" của
/// rohitpaulk.com — có ví dụ X-Forwarded-For thật trên Render và cách bộ phận hỗ trợ của Render khuyên dùng hai tiêu đề này.)
/// Nếu sau này Render bỏ Cloudflare thì hai tiêu đề vắng mặt ⇒ middleware không làm gì, hành vi quay về như cũ.
///
/// 🔧 (2026-11-25, đợt 45) CHỈ TIN CF-Connecting-IP. Đoạn trên đúng với CF-Connecting-IP (Cloudflare luôn đặt và ghi đè),
/// nhưng KHÔNG chắc đúng với True-Client-IP: Cloudflare chỉ đặt tiêu đề đó khi vùng (zone) bật "Add True-Client-IP
/// header" — một tuỳ chọn của Render mà Zenith không kiểm soát và không nhìn thấy được. Zone không bật thì giá trị người
/// dùng TỰ GỬI đi thẳng vào đây; bản cũ lại đọc True-Client-IP TRƯỚC ⇒ đổi tiêu đề này mỗi request là được một ô giới
/// hạn mới, chính sách "auth" (10 lần đăng nhập/phút) mất tác dụng và dò mật khẩu không bị chặn. Bỏ hẳn nó: CF-Connecting-IP
/// cho cùng một địa chỉ ở mọi request thật nên không mất gì, và thiếu tiêu đề thì giữ nguyên địa chỉ kết nối (an toàn).
///
/// Kèm theo: X-Forwarded-Proto = https ⇒ đặt Request.Scheme = "https". Render cắt TLS ở proxy rồi chuyển HTTP thường vào
/// container; không sửa thì ứng dụng tưởng mọi yêu cầu là http — HSTS không bao giờ được gửi, và đường dẫn tuyệt đối
/// dựng từ Request.Scheme sẽ là http://.
/// </summary>
public class RenderProxyHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public RenderProxyHeadersMiddleware(RequestDelegate next) => _next = next;

    public Task InvokeAsync(HttpContext context)
    {
        var ip = DiaChiThat(context.Request.Headers);
        if (ip != null) context.Connection.RemoteIpAddress = ip;

        // Lấy phần tử ĐẦU: đó là giao thức trình duyệt đã dùng để vào chặng đầu tiên (Cloudflare).
        var giaoThuc = context.Request.Headers["X-Forwarded-Proto"].ToString().Split(',')[0].Trim();
        if (giaoThuc.Equals("https", StringComparison.OrdinalIgnoreCase))
            context.Request.Scheme = "https";

        return _next(context);
    }

    /// <summary>
    /// Địa chỉ thật của người dùng theo tiêu đề Cloudflare — CHỈ CF-Connecting-IP (xem chú thích lớp, đợt 45). Công khai
    /// và tĩnh để test kiểm được luật này mà không phải dựng cả pipeline (Zenith.Web.Tests/BaoMat/ProxyIpTests).
    /// </summary>
    public static IPAddress? DiaChiThat(IHeaderDictionary headers)
        => DocIp(headers["CF-Connecting-IP"].ToString());

    private static IPAddress? DocIp(string giaTri)
        => !string.IsNullOrWhiteSpace(giaTri) && IPAddress.TryParse(giaTri.Trim(), out var ip) ? ip : null;
}
