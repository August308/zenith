using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Zenith.Application.Features.Tokens;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Cấu hình cổng VNPay — đọc từ "Vnpay:TmnCode", "Vnpay:HashSecret", "Vnpay:PaymentUrl".
/// Thiếu mã hoặc khoá ⇒ <see cref="IsConfigured"/> = false và trang nạp chạy chế độ THANH TOÁN MÔ PHỎNG.
/// </summary>
public sealed record VnPayConfig(string TmnCode, string HashSecret, string PaymentUrl, string? ReturnUrl = null)
{
    // 🔧 (2026-12-20, đợt 55.1) Email cấp merchant thử nghiệm của VNPay (đăng ký ngày 13/12/2026) ghi URL thanh toán trên
    // tên miền sandbox.vnpaytest.vn, không còn là sandbox.vnpayment.vn như tài liệu cũ. Mã website và khoá ký được cấp
    // cho đúng môi trường đó, nên mặc định phải trỏ về đó. Vẫn ghi đè được bằng cấu hình Vnpay:PaymentUrl.
    public const string SandboxUrl = "https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html";
    public const string Version = "2.1.0";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(TmnCode) && !string.IsNullOrWhiteSpace(HashSecret);

    public static VnPayConfig FromConfig(string? tmnCode, string? hashSecret, string? paymentUrl, string? returnUrl)
        => new((tmnCode ?? "").Trim(), (hashSecret ?? "").Trim(),
               string.IsNullOrWhiteSpace(paymentUrl) ? SandboxUrl : paymentUrl.Trim(),
               string.IsNullOrWhiteSpace(returnUrl) ? null : returnUrl.Trim());

    /// <summary>
    /// Gốc (scheme + host) của cổng — để CSP cho phép form gửi tới đó. Chỉ nhận https: CSP form-action với một gốc
    /// http là mở đường gửi dữ liệu thanh toán qua kết nối không mã hoá.
    /// </summary>
    public string? PaymentOrigin
        => Uri.TryCreate(PaymentUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
            ? u.GetLeftPart(UriPartial.Authority) : null;
}

/// <summary>Thông tin một yêu cầu thanh toán gửi sang VNPay.</summary>
public sealed record VnPayRequest(string TxnRef, long AmountVnd, string OrderInfo, string ReturnUrl, string IpAddr,
    DateTime CreatedAtVietnam, int ExpireMinutes = 15);

/// <summary>Các trường VNPay trả về (trang quay về và IPN mang cùng bộ trường).</summary>
public sealed record VnPayResult(string TxnRef, long AmountVnd, string ResponseCode, string TransactionStatus,
    string? TransactionNo, string? BankCode)
{
    /// <summary>Theo tài liệu VNPay: chỉ thành công khi CẢ mã phản hồi lẫn trạng thái giao dịch đều là "00".</summary>
    public bool Success => ResponseCode == "00" && TransactionStatus == "00";
}

/// <summary>
/// 🆕 (2026-12-17, đợt 55) KÝ VÀ KIỂM CHỮ KÝ VNPay 2.1.0 — hàm thuần.
///
/// ━━ CÁCH KÝ (theo thư viện mẫu C# của VNPay) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   1. Lấy mọi trường vnp_* có giá trị (bỏ trường rỗng, bỏ chính vnp_SecureHash và vnp_SecureHashType).
///   2. Sắp tăng dần theo TÊN, so sánh thứ tự byte (ordinal) — không so theo văn hoá: "vnp_TxnRef" phải đứng trước
///      "vnp_Version" ở mọi máy, kể cả máy đặt ngôn ngữ tiếng Việt.
///   3. Nối "tên=giá trị" bằng "&amp;", cả tên lẫn giá trị mã hoá kiểu WebUtility.UrlEncode (khoảng trắng thành "+",
///      ký tự đặc biệt thành %XX viết hoa). Chuỗi này vừa là phần truy vấn của URL, vừa là dữ liệu đem ký.
///   4. HMAC-SHA512 với HashSecret, xuất hex chữ thường ⇒ vnp_SecureHash.
/// Kiểm chữ ký phản hồi: dựng lại đúng chuỗi ở bước 1–3 từ các trường nhận được, ký lại, so không phân biệt hoa thường.
///
/// ━━ VÌ SAO CHỮ KÝ LÀ ĐỦ ĐỂ TIN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi trường (số tiền, mã đơn, mã phản hồi) đi qua trình duyệt của người dùng, ai cũng sửa được. Chỉ VNPay và máy chủ
/// Zenith biết HashSecret, nên sửa một chữ số là chữ ký sai. Ngoài chữ ký còn đối chiếu số tiền với đơn đã lưu: chữ
/// ký đúng nhưng số tiền khác đơn nghĩa là đơn này không phải đơn kia.
/// </summary>
public static class VnPay
{
    private static readonly string[] BoQuaKhiKy = { "vnp_SecureHash", "vnp_SecureHashType" };

    /// <summary>Dựng URL chuyển người dùng sang trang thanh toán VNPay.</summary>
    public static string BuildPaymentUrl(VnPayConfig cfg, VnPayRequest r)
    {
        if (!cfg.IsConfigured) throw new InvalidOperationException("VNPay chưa được cấu hình");
        var truong = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Version"] = VnPayConfig.Version,
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = cfg.TmnCode,
            // VNPay nhận số tiền nhân 100 (bỏ phần thập phân): 10.000đ ⇒ 1000000.
            ["vnp_Amount"] = (r.AmountVnd * 100).ToString(CultureInfo.InvariantCulture),
            ["vnp_CreateDate"] = r.CreatedAtVietnam.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            ["vnp_ExpireDate"] = r.CreatedAtVietnam.AddMinutes(r.ExpireMinutes).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            ["vnp_CurrCode"] = "VND",
            ["vnp_IpAddr"] = NormalizeIp(r.IpAddr),
            ["vnp_Locale"] = "vn",
            ["vnp_OrderInfo"] = AsciiOrderInfo(r.OrderInfo),
            ["vnp_OrderType"] = "other",
            ["vnp_ReturnUrl"] = r.ReturnUrl,
            ["vnp_TxnRef"] = r.TxnRef,
        };
        var truyVan = BuildSignData(truong);
        return cfg.PaymentUrl + "?" + truyVan + "&vnp_SecureHash=" + HmacSha512Hex(cfg.HashSecret, truyVan);
    }

    /// <summary>Chuỗi đem ký: các trường vnp_* có giá trị, sắp theo tên (ordinal), "tên=giá trị" đã mã hoá, nối "&amp;".</summary>
    public static string BuildSignData(IEnumerable<KeyValuePair<string, string>> fields)
        => string.Join("&", fields
            .Where(kv => kv.Key.StartsWith("vnp_", StringComparison.Ordinal)
                         && !BoQuaKhiKy.Contains(kv.Key, StringComparer.Ordinal)
                         && !string.IsNullOrEmpty(kv.Value))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => WebUtility.UrlEncode(kv.Key) + "=" + WebUtility.UrlEncode(kv.Value)));

    /// <summary>HMAC-SHA512, hex chữ thường — đúng dạng VNPay sinh và chờ nhận.</summary>
    public static string HmacSha512Hex(string secret, string data)
    {
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(data))).ToLowerInvariant();
    }

    /// <summary>
    /// Chữ ký của phản hồi có đúng không. So sánh thời gian hằng (FixedTimeEquals) dù rủi ro dò từng byte ở đây thấp:
    /// đây là cửa tiền, không có lý do gì để chọn phép so sánh yếu hơn.
    /// </summary>
    public static bool VerifySignature(IEnumerable<KeyValuePair<string, string>> query, string secret)
    {
        var ds = query.ToList();
        var nhan = ds.FirstOrDefault(kv => kv.Key == "vnp_SecureHash").Value;
        if (string.IsNullOrWhiteSpace(nhan) || string.IsNullOrEmpty(secret)) return false;
        var tinh = HmacSha512Hex(secret, BuildSignData(ds));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(tinh), Encoding.ASCII.GetBytes(nhan.Trim().ToLowerInvariant()));
    }

    /// <summary>Đọc các trường kết quả. Thiếu mã đơn hay số tiền không hợp lệ ⇒ null (coi như phản hồi hỏng).</summary>
    public static VnPayResult? ReadResult(IEnumerable<KeyValuePair<string, string>> query)
    {
        var d = query.GroupBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);
        string? Lay(string k) => d.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        var ma = Lay("vnp_TxnRef");
        if (ma == null || !long.TryParse(Lay("vnp_Amount"), NumberStyles.None, CultureInfo.InvariantCulture, out var tien) || tien % 100 != 0)
            return null;
        return new VnPayResult(ma, tien / 100, Lay("vnp_ResponseCode") ?? "", Lay("vnp_TransactionStatus") ?? "",
            Lay("vnp_TransactionNo"), Lay("vnp_BankCode"));
    }

    /// <summary>
    /// vnp_OrderInfo: VNPay yêu cầu tiếng Việt KHÔNG DẤU, không ký tự đặc biệt, tối đa 255 ký tự. Bỏ dấu bằng tách tổ hợp
    /// Unicode (đ/Đ không tách được nên đổi tay), giữ chữ, số, khoảng trắng.
    /// </summary>
    public static string AsciiOrderInfo(string text)
    {
        var tach = (text ?? "").Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(tach.Length);
        foreach (var c in tach)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c < 128 && (char.IsLetterOrDigit(c) || c == ' ')) sb.Append(c);
            else if (char.IsWhiteSpace(c)) sb.Append(' ');
        }
        var gon = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (gon.Length == 0) gon = "Nap token Zenith";
        return gon.Length > 255 ? gon[..255] : gon;
    }

    /// <summary>
    /// vnp_IpAddr dài 7–45 ký tự. "::1" (máy dev chạy IPv6) chỉ 3 ký tự ⇒ VNPay từ chối cả yêu cầu; đổi địa chỉ vòng
    /// lặp và địa chỉ thiếu thành 127.0.0.1.
    /// </summary>
    public static string NormalizeIp(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip) || ip == "::1") return "127.0.0.1";
        if (ip.StartsWith("::ffff:", StringComparison.Ordinal)) ip = ip[7..];
        return ip.Length is >= 7 and <= 45 ? ip : "127.0.0.1";
    }

    /// <summary>Lời giải thích cho người dùng theo vnp_ResponseCode (các mã trong tài liệu VNPay).</summary>
    public static string ResponseMessage(string? code) => code switch
    {
        "00" => "Giao dịch thành công.",
        "07" => "Giao dịch bị nghi ngờ gian lận — tiền đã trừ, VNPay đang giữ để kiểm tra.",
        "09" => "Thẻ hoặc tài khoản chưa đăng ký dịch vụ Internet Banking.",
        "10" => "Xác thực thông tin thẻ hoặc tài khoản sai quá 3 lần.",
        "11" => "Đã hết thời gian chờ thanh toán. Vui lòng tạo lại giao dịch.",
        "12" => "Thẻ hoặc tài khoản đang bị khoá.",
        "13" => "Nhập sai mật khẩu xác thực giao dịch (OTP).",
        "24" => "Bạn đã huỷ giao dịch.",
        "51" => "Tài khoản không đủ số dư.",
        "65" => "Tài khoản đã vượt hạn mức giao dịch trong ngày.",
        "75" => "Ngân hàng thanh toán đang bảo trì.",
        "79" => "Nhập sai mật khẩu thanh toán quá số lần quy định.",
        _ => "Giao dịch không thành công."
    };
}

/// <summary>Mã trả lời IPN theo tài liệu VNPay — VNPay gọi lại tối đa 10 lần khi nhận mã khác 00 và 02.</summary>
public static class VnPayIpnCode
{
    public const string Confirmed = "00";        // Confirm Success — đã cập nhật đơn
    public const string OrderNotFound = "01";
    public const string AlreadyConfirmed = "02";
    public const string InvalidAmount = "04";
    public const string InvalidSignature = "97";
    public const string Unknown = "99";

    public static string Message(string code) => code switch
    {
        Confirmed => "Confirm Success",
        OrderNotFound => "Order not found",
        AlreadyConfirmed => "Order already confirmed",
        InvalidAmount => "Invalid amount",
        InvalidSignature => "Invalid signature",
        _ => "Unknown error"
    };
}
