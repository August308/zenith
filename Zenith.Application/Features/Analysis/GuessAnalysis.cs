namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) ĐOÁN BỪA hay THÀNH THẠO — kết luận theo CẢ NHÓM câu trả lời nhanh, không theo từng câu. Hàm thuần.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Luật cũ: "2 bài gần nhất đều dưới 45 giây VÀ dưới 60 điểm ⇒ đang đoán". 45 giây cho CẢ BÀI, bất kể bài 5 câu hay 20
/// câu; còn ResponseDiagnosis thì gắn "có thể là may" cho câu khó được trả lời nhanh nhất TRONG BÀI — tức là học sinh giỏi
/// biết ngay đáp án hai câu khó (3 giây so với 10 giây các câu khác) vẫn bị nhận xét "có thể là may" dù làm đúng 10/10.
///
/// Tốc độ MỘT MÌNH không bao giờ là bằng chứng đoán bừa. Đoán bừa có chữ ký riêng: nhanh hơn thời gian đọc đề VÀ tỉ lệ
/// đúng xấp xỉ mức may rủi (1/k). Người giỏi làm nhanh thì nhanh mà ĐÚNG NHIỀU — đúng 9/10 câu nhanh trên trắc nghiệm 4
/// phương án có xác suất do may chỉ khoảng 3·10⁻⁵, nên đó là thành thạo, không phải đoán.
///
/// ━━ LUẬT (kiểm định nhị thức một phía) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   Đoán bừa    : ≥ <see cref="MinRapidForGuess"/> câu nhanh, tỉ lệ đúng ≤ may rủi + <see cref="GuessMargin"/>, và kết quả
///                 KHÔNG bác bỏ được giả thuyết "chọn ngẫu nhiên" (P(X ≥ k) ≥ 5%).
///   Thành thạo  : ≥ <see cref="MinRapidForFluent"/> câu nhanh, tỉ lệ đúng ≥ 80% và P(X ≥ k | may rủi) &lt; 1%.
/// Ngưỡng nghiêng về phía KHÔNG gắn nhãn: gắn nhầm "đoán bừa" cho người giỏi làm mất niềm tin vào cả trang, còn bỏ sót
/// một lần đoán trúng thì lần kiểm trễ bằng câu mới sẽ bắt lại.
/// </summary>
public static class GuessAnalysis
{
    public const int MinRapidForGuess = 5;
    public const int MinRapidForFluent = 3;
    public const double GuessMargin = 0.15;

    /// <summary>Tóm tắt nhóm câu trả lời nhanh.</summary>
    public sealed record Summary(int Rapid, int RapidCorrect, double MeanChance, double TailProbability,
        bool LooksLikeGuessing, bool LooksFluent)
    {
        public static readonly Summary None = new(0, 0, 0, 1, false, false);
        public double RapidAccuracy => Rapid == 0 ? 0 : (double)RapidCorrect / Rapid;
    }

    /// <summary>P(X ≥ k) với X ~ Nhị thức(n, p) — xác suất đúng ít nhất k câu nếu chỉ chọn ngẫu nhiên.</summary>
    public static double BinomialUpperTail(int n, int k, double p)
    {
        if (k <= 0) return 1;
        if (k > n) return 0;
        p = Math.Clamp(p, 0, 1);
        if (p <= 0) return 0;
        if (p >= 1) return 1;
        // Cộng trong miền log để n lớn không tràn số.
        double tong = 0;
        for (var i = k; i <= n; i++)
            tong += Math.Exp(LogChoose(n, i) + i * Math.Log(p) + (n - i) * Math.Log(1 - p));
        return Math.Clamp(tong, 0, 1);
    }

    private static double LogChoose(int n, int k)
    {
        double s = 0;
        for (var i = 1; i <= k; i++) s += Math.Log(n - k + i) - Math.Log(i);
        return s;
    }

    /// <summary>Phân tích một nhóm câu trả lời NHANH (đã lọc sẵn): đúng/sai và xác suất đoán trúng của từng câu.</summary>
    public static Summary Analyze(IEnumerable<(bool Correct, double Chance)>? rapid)
    {
        var ds = rapid?.ToList() ?? new();
        if (ds.Count == 0) return Summary.None;
        var n = ds.Count;
        var k = ds.Count(x => x.Correct);
        var c = Math.Clamp(ds.Average(x => x.Chance), 0, 0.95);
        var duoi = BinomialUpperTail(n, k, c);
        var tiLe = (double)k / n;
        var doan = n >= MinRapidForGuess && tiLe <= c + GuessMargin && duoi >= 0.05;
        var thao = n >= MinRapidForFluent && tiLe >= 0.8 && duoi < 0.01;
        return new Summary(n, k, Math.Round(c, 3), duoi, doan, thao);
    }
}
