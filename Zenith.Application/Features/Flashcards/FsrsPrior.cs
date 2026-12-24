namespace Zenith.Application.Features.Flashcards;

/// <summary>
/// 🆕 (2026-12-24, đợt 60) PHÂN BỐ THAM SỐ FSRS TRONG DÂN SỐ — điều đã biết về trí nhớ con người TRƯỚC khi nhìn lịch sử của một người.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <see cref="FsrsOptimizer"/> học 21 tham số từ vài trăm lần ôn. Với chừng đó dữ liệu, nhiều tham số gần như không được
/// quan sát (người chưa từng bấm "Khó" thì không có gì để học w[15]), và bộ tối ưu tự do đẩy chúng tới giá trị vô lý miễn là
/// log-loss trên phần học giảm được một chút. Đo trên 12 người dùng Anki thật (24/12/2026): bộ riêng học kiểu đó làm dự đoán
/// TƯƠNG LAI kém đi ở trung bình 0,019 log-loss, dù đẹp hơn trên quá khứ.
///
/// Cách sửa là cách thống kê Bayes vẫn làm: thêm vào hàm mục tiêu một khoản phạt khi tham số đi xa giá trị thường gặp ở người
/// khác, xa bao nhiêu thì tính bằng độ lệch chuẩn GIỮA NGƯỜI VỚI NGƯỜI của chính tham số đó:
///     mục tiêu = Σ log-loss + (Strength / 2) · Σᵢ ((xᵢ − Meanᵢ) / StandardDeviationᵢ)²
/// Dữ liệu ít ⇒ khoản phạt lớn so với log-loss ⇒ gần người thường. Dữ liệu nhiều ⇒ log-loss lấn át ⇒ tham số thật sự là của
/// riêng người đó. Không phải chọn "từ bao nhiêu lần ôn thì tin": tỉ lệ đó tự ra từ công thức.
///
/// ━━ SỐ LẤY TỪ ĐÂU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Kho open-spaced-repetition/srs-benchmark công bố bộ tham số FSRS-6 huấn luyện riêng cho từng người trong 9.999 người dùng
/// Anki. Ở đây chỉ lấy 3.852 người có từ 20.000 lần ôn, vì người ôn ít thì tham số đã bị chính bộ huấn luyện của kho đó kéo
/// về mặc định, lấy cả vào sẽ tưởng con người giống nhau hơn thực tế. Mean là trung vị; StandardDeviation là khoảng giữa
/// phân vị 10% và 90% chia cho 2,563 (bền với các giá trị ngoại lai).
///
/// Bốn tham số đầu (độ bền ban đầu, tính bằng ngày) xét theo LOGARIT: 1 ngày so với 2 ngày khác nhau nhiều như 10 so với 20.
/// </summary>
public static class FsrsPrior
{
    /// <summary>Số tham số đầu tiên được xét theo logarit tự nhiên.</summary>
    public const int LogScaleCount = 4;

    /// <summary>
    /// Độ mạnh của khoản phạt. 1 là đúng công thức Bayes nếu mọi lần ôn độc lập với nhau; thực tế các lần ôn của cùng một thẻ
    /// phụ thuộc nhau nên lượng thông tin thật ít hơn số dòng, phải kéo mạnh hơn. Chọn trong {0,25 … 16} trên lịch sử của MỘT
    /// người, rồi kiểm một lần trên 11 người khác (xem BAN-GIAO.md 6zd.25).
    /// </summary>
    public const double Strength = 4.0;

    /// <summary>Giá trị thường gặp (4 số đầu là ln của số ngày).</summary>
    public static ReadOnlySpan<double> Mean => new[]
    {
        -1.5604, -0.0790, 1.0182, 2.6686,
        6.3737, 0.6059, 3.1376, 0.0104,
        1.7981, 0.1845, 0.8422,
        1.4461, 0.0622, 0.3520, 1.7194,
        0.2572, 2.1872, 0.8268, 0.0705, 0.1578, 0.1893
    };

    /// <summary>Độ lệch chuẩn giữa người với người (cùng thang với <see cref="Mean"/>).</summary>
    public static ReadOnlySpan<double> StandardDeviation => new[]
    {
        1.2739, 1.4260, 1.4273, 1.3089,
        0.4902, 0.2631, 0.5020, 0.0519,
        0.3569, 0.1782, 0.2837,
        0.2227, 0.0620, 0.1483, 0.4623,
        0.2773, 0.9598, 0.3202, 0.2124, 0.1235, 0.1426
    };

    /// <summary>Khoản phạt cho một bộ 21 tham số, cùng đơn vị với TỔNG log-loss. Bằng 0 khi trùng giá trị thường gặp.</summary>
    public static double Penalty(double[] w)
    {
        ReadOnlySpan<double> tb = Mean, sd = StandardDeviation;
        double tong = 0;
        for (var i = 0; i < tb.Length; i++)
        {
            var z = (ToScale(i, w[i]) - tb[i]) / sd[i];
            tong += z * z;
        }
        return Strength / 2.0 * tong;
    }

    /// <summary>Đổi giá trị tham số thứ <paramref name="i"/> sang thang đang xét.</summary>
    public static double ToScale(int i, double value) => i < LogScaleCount ? Math.Log(Math.Max(value, 1e-3)) : value;

    /// <summary>Ngược lại của <see cref="ToScale"/>.</summary>
    public static double FromScale(int i, double x) => i < LogScaleCount ? Math.Exp(x) : x;
}
