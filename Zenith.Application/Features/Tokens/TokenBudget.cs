using Zenith.Application.Common;

namespace Zenith.Application.Features.Tokens;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Hạn mức token miễn phí của MỘT người dùng — đọc từ cấu hình "Tokens:*".
///
/// Hai tầng, giống cách Claude giới hạn người dùng:
///   • PHIÊN <see cref="WindowHours"/> giờ: bắt đầu từ lượt gọi AI đầu tiên, hết giờ thì tự hồi lại đầy.
///     Chặn kiểu "dồn cả ngày vào một buổi" — một kịch bản spam chạy liên tục sẽ chạm trần phiên rất nhanh.
///   • TUẦN: hồi lại lúc 00:00 thứ Hai giờ Việt Nam. Hết tuần thì hết luôn phần miễn phí, dù phiên còn.
/// Hết miễn phí ⇒ chỉ còn token đã NẠP (không hết hạn) — đó là lối đi duy nhất để dùng tiếp ngay.
///
/// <see cref="MinToStart"/>: số token tối thiểu phải còn mới được BẮT ĐẦU một lượt AI. Số token của một lượt chỉ biết
/// SAU khi mô hình trả lời, nên không thể trừ trước; ngưỡng này giữ cho phần vượt (lượt cuối dùng quá số dư) nhỏ:
/// người còn 50 token không mở được một lượt sinh quiz tốn 8.000 token.
/// </summary>
public sealed record TokenLimits(long WindowTokens, long WeekTokens, int WindowHours, long MinToStart)
{
    public const long DefaultWindowTokens = 100_000;
    public const long DefaultWeekTokens = 500_000;
    public const int DefaultWindowHours = 4;
    public const long DefaultMinToStart = 2_000;

    public static TokenLimits Default { get; } = new(DefaultWindowTokens, DefaultWeekTokens, DefaultWindowHours, DefaultMinToStart);

    /// <summary>
    /// Đọc cấu hình; ô trống / không phải số / số âm ⇒ giá trị mặc định (hỏng theo hướng VẪN có hạn mức, không bao giờ
    /// thành "không giới hạn" vì gõ sai một ký tự). Giờ phiên kẹp 1–24: phiên 0 giờ là chia cho 0, phiên 1000 giờ là
    /// không còn phiên.
    /// </summary>
    public static TokenLimits FromConfig(string? window, string? week, string? hours, string? minToStart)
    {
        static long So(string? s, long macDinh) => long.TryParse(s, out var v) && v >= 0 ? v : macDinh;
        var gio = int.TryParse(hours, out var h) ? Math.Clamp(h, 1, 24) : DefaultWindowHours;
        return new TokenLimits(So(window, DefaultWindowTokens), So(week, DefaultWeekTokens), gio,
            So(minToStart, DefaultMinToStart));
    }
}

/// <summary>Trạng thái ví đúng như lưu trong CSDL (bảng TokenWallets) — hàm thuần chỉ làm việc trên bản sao này.</summary>
public readonly record struct WalletState(
    long Paid, DateTime? WindowStartedAtUtc, long WindowUsed, DateTime? WeekStartUtc, long WeekUsed);

/// <summary>Vì sao không bắt đầu được lượt AI mới: hết phiên, hết tuần, hay không bị chặn.</summary>
public enum TokenBlock { None = 0, Window = 1, Week = 2 }

/// <summary>
/// Ảnh chụp ví TẠI một thời điểm — số đã quy đổi theo phiên/tuần hiện hành (phiên đã hết giờ thì "đã dùng" về 0).
/// Đây là thứ giao diện hiển thị và cổng chặn đọc; không ai đọc thẳng WalletState để tự suy.
/// </summary>
public sealed record TokenSnapshot(
    long WindowUsed, long WindowLimit, int WindowHours, DateTime? WindowResetsAtUtc,
    long WeekUsed, long WeekLimit, DateTime WeekResetsAtUtc,
    long FreeAvailable, long Paid, long Available, long MinToStart,
    bool CanStart, TokenBlock Block)
{
    public int WindowPercentUsed => Phan(WindowUsed, WindowLimit);
    public int WeekPercentUsed => Phan(WeekUsed, WeekLimit);
    private static int Phan(long dung, long tran) => tran <= 0 ? 100 : (int)Math.Clamp(100 * dung / tran, 0, 100);
}

/// <summary>Kết quả trừ một lượt: trạng thái mới + phần lấy từ miễn phí, từ token nạp, và phần vượt.</summary>
public sealed record TokenCharge(WalletState After, long FromFree, long FromPaid, long Overshoot);

/// <summary>
/// 🆕 (2026-12-17, đợt 55) LUẬT VÍ TOKEN — hàm thuần, thời gian là tham số (như FsrsScheduler, AiQuotaRules).
///
/// ━━ THỨ TỰ TRỪ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Miễn phí trước, token nạp sau. Ngược lại thì người đã trả tiền bị trừ tiền cho phần lẽ ra được miễn phí — và phần
/// miễn phí của họ cứ thế hồi lại mà không ai dùng.
///
/// ━━ PHẦN VƯỢT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lượt cuối có thể dùng nhiều hơn số còn lại (biết số token chỉ sau khi mô hình trả lời). Phần vượt KHÔNG làm token
/// nạp âm — người dùng không bao giờ thấy "nợ" — mà cộng vào bộ đếm phiên và tuần (có thể vượt trần). Hệ quả đúng ý:
/// lượt sau bị chặn tới khi phiên/tuần hồi, và phần vượt được "xoá nợ" đúng lúc hồi. Mỗi phiên vượt tối đa một lượt,
/// và <see cref="TokenLimits.MinToStart"/> giữ lượt đó nhỏ.
/// </summary>
public static class TokenBudget
{
    /// <summary>Mốc đầu tuần: 00:00 thứ Hai giờ Việt Nam, trả về dạng UTC (17:00 Chủ nhật UTC).</summary>
    public static DateTime WeekStartUtc(DateTime nowUtc)
    {
        var vn = VietnamTime.FromUtc(nowUtc).Date;
        // DayOfWeek: Chủ nhật = 0 ⇒ lùi 6 ngày; thứ Hai = 1 ⇒ lùi 0 ngày.
        var luiNgay = ((int)vn.DayOfWeek + 6) % 7;
        return VietnamTime.ToUtc(vn.AddDays(-luiNgay));
    }

    /// <summary>Quy đổi trạng thái lưu trữ về phiên/tuần đang hiệu lực tại <paramref name="nowUtc"/>.</summary>
    public static TokenSnapshot Evaluate(WalletState s, TokenLimits l, DateTime nowUtc)
    {
        var phienConHieuLuc = s.WindowStartedAtUtc is DateTime batDau && nowUtc < batDau.AddHours(l.WindowHours);
        var dungPhien = phienConHieuLuc ? Math.Max(0, s.WindowUsed) : 0;
        DateTime? phienHoi = phienConHieuLuc ? s.WindowStartedAtUtc!.Value.AddHours(l.WindowHours) : null;

        var dauTuan = WeekStartUtc(nowUtc);
        var dungTuan = s.WeekStartUtc == dauTuan ? Math.Max(0, s.WeekUsed) : 0;

        var conPhien = l.WindowTokens - dungPhien;
        var conTuan = l.WeekTokens - dungTuan;
        var mienPhi = Math.Max(0, Math.Min(conPhien, conTuan));
        var nap = Math.Max(0, s.Paid);
        var tong = mienPhi + nap;
        var batDauDuoc = tong >= Math.Max(1, l.MinToStart);

        // Chặn vì tầng nào: tầng có ÍT chỗ hơn là tầng đang trói. Hai tầng bằng nhau thì nói "tuần" — đó là tin nặng
        // hơn (chờ tới thứ Hai), nói "phiên" là hứa hẹn sai rằng vài giờ nữa sẽ dùng lại được.
        var chan = batDauDuoc ? TokenBlock.None : conTuan <= conPhien ? TokenBlock.Week : TokenBlock.Window;

        return new TokenSnapshot(dungPhien, l.WindowTokens, l.WindowHours, phienHoi, dungTuan, l.WeekTokens, dauTuan.AddDays(7),
            mienPhi, nap, tong, l.MinToStart, batDauDuoc, chan);
    }

    /// <summary>
    /// Trừ <paramref name="tokens"/> token của MỘT lượt gọi AI. Phiên đã hết giờ ⇒ mở phiên mới tại
    /// <paramref name="nowUtc"/>; sang tuần mới ⇒ bộ đếm tuần về 0. Số ≤ 0 ⇒ không đổi gì.
    /// </summary>
    public static TokenCharge Charge(WalletState s, TokenLimits l, long tokens, DateTime nowUtc)
    {
        if (tokens <= 0) return new TokenCharge(s, 0, 0, 0);

        var phienConHieuLuc = s.WindowStartedAtUtc is DateTime batDau && nowUtc < batDau.AddHours(l.WindowHours);
        var batDauPhien = phienConHieuLuc ? s.WindowStartedAtUtc : nowUtc;
        var dungPhien = phienConHieuLuc ? Math.Max(0, s.WindowUsed) : 0;

        var dauTuan = WeekStartUtc(nowUtc);
        var dungTuan = s.WeekStartUtc == dauTuan ? Math.Max(0, s.WeekUsed) : 0;

        var mienPhi = Math.Max(0, Math.Min(l.WindowTokens - dungPhien, l.WeekTokens - dungTuan));
        var tuMienPhi = Math.Min(tokens, mienPhi);
        var conLai = tokens - tuMienPhi;
        var tuNap = Math.Min(conLai, Math.Max(0, s.Paid));
        var vuot = conLai - tuNap;

        var sau = new WalletState(
            Paid: Math.Max(0, s.Paid) - tuNap,
            WindowStartedAtUtc: batDauPhien,
            WindowUsed: dungPhien + tuMienPhi + vuot,
            WeekStartUtc: dauTuan,
            WeekUsed: dungTuan + tuMienPhi + vuot);
        return new TokenCharge(sau, tuMienPhi, tuNap, vuot);
    }

    /// <summary>Cộng token nạp (đơn VNPay đã xác nhận, Admin tặng). Số ≤ 0 ⇒ không đổi.</summary>
    public static WalletState Credit(WalletState s, long tokens)
        => tokens <= 0 ? s : s with { Paid = Math.Max(0, s.Paid) + tokens };

    /// <summary>
    /// Ước lượng số token khi nhà cung cấp KHÔNG báo về (luồng bị ngắt giữa chừng, phản hồi thiếu trường usage).
    /// Tiếng Việt có dấu với bộ tách từ của Gemini ra khoảng 3 ký tự một token — thô, nên dòng nhật ký được đánh dấu
    /// "ước lượng" để không ai đọc nhầm thành số thật. Không ước lượng thì lượt đó thành miễn phí: đúng lỗ hổng cần bịt.
    /// </summary>
    public static int EstimateTokens(long chars)
        => chars <= 0 ? 0 : (int)Math.Min(int.MaxValue, (chars + 2) / 3);
}
