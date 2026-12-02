using Zenith.Application.Common.DTOs.Analysis;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) DỰ BÁO ĐIỂM THI — biến các mức nắm theo chủ đề thành MỘT con số người học quan tâm nhất:
/// "nếu thi hôm nay thì được khoảng bao nhiêu". Hàm thuần.
///
/// ━━ CÁCH TÍNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Giả định đề phủ các chủ đề theo ĐÚNG tỉ trọng câu người học đã gặp (đề do AI sinh từ cùng tài liệu có xu hướng đó).
/// Mỗi chủ đề t có mức nắm m (đã trừ may rủi) và xác suất đoán trúng c, nên xác suất làm đúng một câu là
///     p = c + (1 − c)·m        (không biết thì vẫn đoán — đúng như lúc thi thật).
/// Điểm dự báo = Σ wₜ·pₜ; khoảng lấy từ cận dưới / cận trên của từng chủ đề (bảo thủ: coi các chủ đề cùng lệch một phía).
/// Chủ đề CHƯA đủ chứng cứ dùng mức trung tính 50% với khoảng 0–100% — không bịa một con số cho chỗ chưa biết, và để
/// độ rộng khoảng nói thật điều đó. <see cref="ExamForecastDto.CoveragePercent"/> cho biết bao nhiêu phần đề đứng trên
/// chứng cứ thật.
///
/// "Chủ đề nên ôn trước" là chủ đề có wₜ·(1 − cₜ)·(0,7 − mₜ) lớn nhất: đưa nó lên mức vững thì tổng điểm tăng nhiều nhất
/// — tức là ưu tiên theo TÁC ĐỘNG, không chỉ theo "điểm thấp nhất" (chủ đề yếu nhất có khi chỉ chiếm 2 câu trong đề).
/// </summary>
public static class ExamForecast
{
    public static ExamForecastDto? For(IReadOnlyList<TopicStatDto>? topics)
    {
        var ds = topics?.Where(t => t.TotalQuestions > 0).ToList() ?? new();
        if (ds.Count == 0) return null;
        var tong = (double)ds.Sum(t => t.TotalQuestions);
        if (tong <= 0) return null;

        double ky = 0, thap = 0, cao = 0, phu = 0;
        string? tot = null; double loiNhat = 0;
        foreach (var t in ds)
        {
            var w = t.TotalQuestions / tong;
            var c = Math.Clamp(t.MeanChance, 0, 0.9);
            var (m, lo, hi) = t.IsConfident
                ? (t.AdjustedPercent / 100, t.LowerBound / 100, t.UpperBound / 100)
                : (0.5, 0.0, 1.0);
            ky += w * (c + (1 - c) * m);
            thap += w * (c + (1 - c) * lo);
            cao += w * (c + (1 - c) * hi);
            if (t.IsConfident) phu += w;

            var loi = t.IsConfident ? w * (1 - c) * Math.Max(0, MasteryEstimate.MasteryThreshold / 100 - m) : 0;
            if (loi > loiNhat) { loiNhat = loi; tot = t.Topic; }
        }

        return new ExamForecastDto
        {
            Expected = Math.Round(ky * 100, 0),
            Low = Math.Round(thap * 100, 0),
            High = Math.Round(cao * 100, 0),
            CoveragePercent = Math.Round(phu * 100, 0),
            BestTopic = tot,
            BestTopicGain = Math.Round(loiNhat * 100, 1),
        };
    }
}
