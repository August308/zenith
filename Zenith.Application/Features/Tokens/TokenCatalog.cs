using System.Globalization;
using Zenith.Application.Common;

namespace Zenith.Application.Features.Tokens;

/// <summary>🆕 (2026-12-17, đợt 55) Một gói nạp: giá (VND) đổi lấy số token cố định.</summary>
public sealed record TokenPackage(string Code, string Name, long AmountVnd, long Tokens);

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Danh mục gói nạp, nhãn chức năng, và các câu thông báo — phần chữ của ví token gom một chỗ
/// để giao diện, cổng chặn và test cùng đọc một nguồn.
/// </summary>
public static class TokenCatalog
{
    /// <summary>
    /// VNPay nhận số tiền từ 5.000đ tới dưới 1 tỷ đồng. Kẹp ngay ở đây: gói nằm ngoài khoảng đó sẽ bị cổng thanh toán
    /// từ chối SAU KHI người dùng đã bấm "Nạp", tức là một đơn treo không bao giờ hoàn tất.
    /// </summary>
    public const long MinAmountVnd = 5_000;
    public const long MaxAmountVnd = 50_000_000;

    public static IReadOnlyList<TokenPackage> DefaultPackages { get; } = new[]
    {
        new TokenPackage("nho", "Gói nhỏ", 10_000, 200_000),
        new TokenPackage("vua", "Gói vừa", 20_000, 500_000),
        new TokenPackage("lon", "Gói lớn", 50_000, 1_500_000),
    };

    /// <summary>
    /// Đọc "Tokens:Packages" dạng <c>ma:tên:giá:token;…</c> (vd <c>nho:Gói nhỏ:10000:200000</c>). Gói nào sai định dạng,
    /// trùng mã hay giá ngoài khoảng VNPay nhận thì BỎ gói đó; không còn gói hợp lệ nào thì dùng gói mặc định — cấu hình
    /// gõ sai không được làm trang nạp trống trơn.
    /// </summary>
    public static IReadOnlyList<TokenPackage> ParsePackages(string? config)
    {
        if (string.IsNullOrWhiteSpace(config)) return DefaultPackages;
        var ds = new List<TokenPackage>();
        foreach (var muc in config.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = muc.Split(':', StringSplitOptions.TrimEntries);
            if (p.Length != 4) continue;
            if (!IsValidCode(p[0]) || string.IsNullOrWhiteSpace(p[1])) continue;
            if (!long.TryParse(p[2], out var gia) || gia < MinAmountVnd || gia > MaxAmountVnd) continue;
            if (!long.TryParse(p[3], out var token) || token <= 0) continue;
            if (ds.Any(x => x.Code == p[0])) continue;
            ds.Add(new TokenPackage(p[0], p[1], gia, token));
        }
        return ds.Count > 0 ? ds : DefaultPackages;
    }

    /// <summary>Mã gói đi qua form và URL: chỉ chữ thường không dấu, số, gạch ngang; 1–20 ký tự.</summary>
    public static bool IsValidCode(string? code)
        => !string.IsNullOrEmpty(code) && code.Length <= 20 && code.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    // ── Nhãn chức năng cho bảng "dùng vào việc gì" ─────────────────────────────────────────────────────────────────

    /// <summary>Mã chức năng ghi trong nhật ký cho việc xử lý tài liệu chạy nền (không có controller nào đứng sau).</summary>
    public const string FeatureDocumentProcessing = "DocumentProcessing";

    /// <summary>
    /// Nhật ký lưu MÃ (tên controller) chứ không lưu nhãn tiếng Việt: đổi cách gọi một chức năng thì không phải sửa dữ
    /// liệu cũ. Mã lạ (controller mới chưa có tên ở đây) hiện "Khác" — không bao giờ in mã kỹ thuật ra giao diện.
    /// </summary>
    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Chat"] = "Hỏi đáp tài liệu",
        ["Quiz"] = "Quiz",
        ["Flashcard"] = "Thẻ ghi nhớ",
        ["Document"] = "Tài liệu (tóm tắt, sơ đồ, nghe)",
        [FeatureDocumentProcessing] = "Xử lý tài liệu tải lên",
        ["Analysis"] = "Phân tích điểm yếu",
        ["Remediation"] = "Ca chữa điểm yếu",
        ["Tutor"] = "Gia sư AI",
        ["Practice"] = "Luyện tập theo điểm yếu",
        ["Exam"] = "Đề thi",
        ["WordShooter"] = "Bắn Chữ",
    };

    public static string FeatureLabel(string? code)
        => code != null && Labels.TryGetValue(code, out var nhan) ? nhan : "Khác";

    // ── Định dạng số và câu thông báo ───────────────────────────────────────────────────────────────────────────────

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Số đầy đủ kiểu Việt Nam: 76.550.</summary>
    public static string Number(long n) => n.ToString("N0", Vi);

    /// <summary>Số gọn cho ô đếm trên thanh trên: 980 · 9,5k · 77k · 1,5M.</summary>
    public static string Compact(long n)
    {
        if (n < 0) n = 0;
        if (n < 1_000) return n.ToString(Vi);
        if (n < 10_000) return (Math.Floor(n / 100.0) / 10).ToString("0.#", Vi) + "k";
        if (n < 1_000_000) return (n / 1_000).ToString(Vi) + "k";
        return (Math.Floor(n / 100_000.0) / 10).ToString("0.#", Vi) + "M";
    }

    /// <summary>Tiền: 20.000đ.</summary>
    public static string Money(long vnd) => vnd.ToString("N0", Vi) + "đ";

    /// <summary>Mốc hồi lại, giờ Việt Nam: "18:40 hôm nay" · "00:00 thứ Hai 21/12".</summary>
    public static string ResetLabel(DateTime resetUtc, DateTime nowUtc)
    {
        var luc = VietnamTime.FromUtc(resetUtc);
        var homNay = VietnamTime.FromUtc(nowUtc).Date;
        if (luc.Date == homNay) return luc.ToString("HH:mm", Vi) + " hôm nay";
        if (luc.Date == homNay.AddDays(1)) return luc.ToString("HH:mm", Vi) + " ngày mai";
        return luc.ToString("HH:mm", Vi) + " " + Thu(luc.DayOfWeek) + " " + luc.ToString("dd/MM", Vi);
    }

    private static string Thu(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "thứ Hai", DayOfWeek.Tuesday => "thứ Ba", DayOfWeek.Wednesday => "thứ Tư",
        DayOfWeek.Thursday => "thứ Năm", DayOfWeek.Friday => "thứ Sáu", DayOfWeek.Saturday => "thứ Bảy",
        _ => "Chủ nhật"
    };

    /// <summary>
    /// Câu báo khi cổng chặn một lượt AI. Nói ĐÚNG tầng đang chặn và đúng giờ hồi — "hết lượt, thử lại sau" mà không
    /// nói bao giờ thì người dùng bấm thử lại mãi. Câu luôn chỉ đường nạp thêm, vì đó là lối duy nhất dùng tiếp ngay.
    /// </summary>
    public static string BlockedMessage(TokenSnapshot s, DateTime nowUtc)
    {
        var nap = "Muốn dùng tiếp ngay, nạp thêm token ở trang Token của bạn (/token).";
        return s.Block switch
        {
            TokenBlock.Window when s.WindowResetsAtUtc is DateTime hoi =>
                $"Bạn đã dùng hết token miễn phí của phiên {s.WindowHours} giờ. Phiên hồi lại lúc {ResetLabel(hoi, nowUtc)}. {nap}",
            TokenBlock.Week =>
                $"Bạn đã dùng hết token miễn phí của tuần này. Hạn mức tuần hồi lại lúc {ResetLabel(s.WeekResetsAtUtc, nowUtc)}. {nap}",
            _ => $"Số token còn lại ({Number(s.Available)}) chưa đủ để bắt đầu một lượt AI (cần tối thiểu {Number(s.MinToStart)}). {nap}"
        };
    }
}
