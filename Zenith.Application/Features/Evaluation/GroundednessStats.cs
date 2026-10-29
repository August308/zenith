using Zenith.Application.Common;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Features.Evaluation;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Tổng hợp tỉ lệ BÁM NGUỒN trên các câu trả lời thật.
///
/// ━━ VÌ SAO LẤY TỪ CÂU TRẢ LỜI THẬT CHỨ KHÔNG ĐO TRONG BỘ ĐÁNH GIÁ ━━━━━━━━━━━━━━━━━━━━
/// Kiểm chứng một câu trả lời tốn tới 12 lượt xếp hạng lại (mỗi mệnh đề một lượt), mà khoá
/// dùng thử chỉ có 10 lượt mỗi phút. Đo bám nguồn cho 30 câu đánh giá = 360 lượt = hơn nửa
/// tiếng, và trong lúc đó chat của mọi người mất bước xếp hạng lại. Trong khi đó mỗi câu trả
/// lời thật ĐÃ được kiểm và kết quả đã nằm sẵn trong ChatMessage.GroundednessJson từ đợt 5 —
/// chỉ chưa ai cộng lại. Lớp này cộng lại.
///
/// Hệ quả phải ghi rõ khi trích số: đây là số trên các câu hỏi người dùng thật đã hỏi, không
/// phải trên bộ câu hỏi đánh giá; và chỉ gồm những câu KIỂM ĐƯỢC (câu lấy từ bộ nhớ đệm, câu
/// trả lời dự phòng, và những lượt hết hạn mức không có báo cáo nên không nằm trong mẫu).
/// </summary>
public static class GroundednessStats
{
    /// <param name="Answers">Số câu trả lời có báo cáo đọc được.</param>
    /// <param name="Claims">Tổng số mệnh đề đã kiểm.</param>
    /// <param name="MeanPercent">Trung bình tỉ lệ bám nguồn theo CÂU TRẢ LỜI.</param>
    /// <param name="HighShare">Tỉ lệ câu trả lời bám nguồn từ 80% trở lên (mức "xanh" trên giao diện).</param>
    /// <param name="LowShare">Tỉ lệ câu trả lời bám nguồn dưới 50% (mức "đỏ").</param>
    public sealed record Summary(int Answers, int Claims, double MeanPercent, int MedianPercent, double HighShare, double LowShare);

    public static Summary Summarize(IEnumerable<string?> groundednessJsons)
    {
        var phanTram = new List<double>();
        var soMenhDe = 0;

        foreach (var json in groundednessJsons ?? Enumerable.Empty<string?>())
        {
            var bc = GroundednessAnalyzer.Parse(json);
            // Báo cáo không có mệnh đề nào = không kiểm được gì; tính nó là 0% sẽ kéo tụt trung
            // bình bằng một câu chưa hề được kiểm (cùng nguyên tắc với giao diện chat).
            if (bc is not { } b || b.Claims.Count == 0) continue;

            phanTram.Add(Math.Clamp(b.GroundedPercent, 0, 100));
            soMenhDe += b.Claims.Count;
        }

        if (phanTram.Count == 0) return new Summary(0, 0, 0, 0, 0, 0);

        double n = phanTram.Count;
        return new Summary(
            Answers:       phanTram.Count,
            Claims:        soMenhDe,
            MeanPercent:   Math.Round(phanTram.Average(), 1),
            MedianPercent: PerfStats.Percentile(phanTram.Select(p => (int)Math.Round(p)).ToList(), 50),
            HighShare:     Math.Round(phanTram.Count(p => p >= 80) / n, 4),
            LowShare:      Math.Round(phanTram.Count(p => p < 50) / n, 4));
    }
}
