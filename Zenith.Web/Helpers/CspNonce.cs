using Microsoft.AspNetCore.Http;

namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-09-04, đợt 6) Sinh và tra "nonce" cho Content Security Policy.
///
/// ━━ NONCE LÀ GÌ VÀ VÌ SAO NÓ CHỐNG ĐƯỢC XSS ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nonce là một chuỗi ngẫu nhiên SINH MỚI CHO TỪNG REQUEST, xuất hiện ở hai nơi: trong tiêu
/// đề CSP và trong thuộc tính nonce của mỗi khối &lt;script&gt; do chính máy chủ viết ra.
/// Trình duyệt chỉ chạy khối script nào mang đúng chuỗi đó.
///
/// Điểm mấu chốt: kẻ tấn công chèn được HTML vào trang (qua một trường dữ liệu chưa lọc kỹ)
/// KHÔNG thể đoán ra nonce của request đó, vì nó chỉ tồn tại trong đúng lần trả lời ấy. Nên
/// thẻ &lt;script&gt; họ chèn vào sẽ bị trình duyệt từ chối chạy, dù nó nằm ngay cạnh script
/// hợp lệ.
///
/// ━━ VÌ SAO PHẢI MỚI MỖI REQUEST ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một nonce cố định (đặt trong cấu hình chẳng hạn) là VÔ DỤNG HOÀN TOÀN: chỉ cần xem mã
/// nguồn trang một lần là biết chuỗi đó và dùng lại được mãi mãi. Nonce cố định còn tệ hơn
/// không có nonce, vì nó tạo cảm giác an toàn giả.
///
/// ━━ VÌ SAO 128 BIT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đúng mức W3C khuyến nghị cho nonce CSP. Ngắn hơn thì về lý thuyết đoán được trong một
/// cuộc tấn công có nhiều lượt thử; dài hơn không thêm gì ngoài vài byte mỗi request.
/// Dùng RandomNumberGenerator (bộ sinh số ngẫu nhiên mật mã) chứ KHÔNG dùng Random: Random
/// là bộ sinh giả ngẫu nhiên có thể dự đoán được nếu biết vài giá trị đầu ra — đúng thứ
/// nonce sinh ra để chống lại.
/// </summary>
public static class CspNonce
{
    /// <summary>Khoá trong HttpContext.Items. Đặt tên có tiền tố dự án để không đụng khoá khác.</summary>
    public const string ItemKey = "zenith-csp-nonce";

    /// <summary>Sinh một nonce mới, dạng base64.</summary>
    public static string Generate()
    {
        var bytes = new byte[16];   // 128 bit
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes);
    }

    /// <summary>
    /// Nonce của request hiện tại, để view gắn vào &lt;script nonce="..."&gt;.
    ///
    /// Trả chuỗi RỖNG nếu không có (ví dụ trang được render ngoài một request thật, như khi
    /// dựng email). Chuỗi rỗng làm script đó không chạy — đúng hơn là ném ngoại lệ và làm
    /// trắng cả trang, và cũng đúng hơn là bịa ra một nonce không khớp tiêu đề CSP.
    /// </summary>
    public static string Of(HttpContext? context)
        => context?.Items.TryGetValue(ItemKey, out var value) == true && value is string s
            ? s
            : string.Empty;
}
