using Zenith.Application.Features.Analysis;
using Zenith.Domain.Enums;
namespace Zenith.Application.Common.DTOs.Analysis;
/// <summary>♻️ EduRAG: AIService.GenerateRecommendation nâng cấp — N topic thay 2 topic cứng.</summary>
public class WeaknessReportDto
{
    public List<TopicStatDto> TopicStats { get; set; } = new();       // Dữ liệu radar chart
    public List<SuggestionDto> Suggestions { get; set; } = new();    // Top 2 từ 8 patterns
    public double RiskScore { get; set; }                            // 0–100 ♻️ EduRAG
    public RiskLevel RiskLevel { get; set; }                         // ♻️ EduRAG
    public List<string> PatternsDetected { get; set; } = new();
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;

    // 🆕 (2026-08-25) Wire ActivityLogRepository.GetBestStudyHourAsync — repo đã có sẵn logic
    // đúng (♻️ EduRAG BestHourDetection, comment trong UserActivityLog.cs đã nhắc tới) nhưng
    // chưa từng được gọi ở bất kỳ đâu trong Application layer. Null nếu chưa đủ activity log.
    public int? BestStudyHour { get; set; }

    // ── 🆕 (2026-11-30, đợt 46) ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Báo cáo này dựa trên bao nhiêu bằng chứng THẬT — để trang nói rõ vì sao lần làm lại không làm "hết yếu".</summary>
    public EvidenceSummaryDto Evidence { get; set; } = new();

    /// <summary>Kết luận về các câu trả lời NHANH gần đây: đoán bừa, thành thạo, hay chưa đủ để nói (null = chưa có số liệu).</summary>
    public GuessSummaryDto? Guessing { get; set; }

    /// <summary>Dự báo điểm nếu thi hôm nay trên đúng các chủ đề đã học (null = chưa đủ chứng cứ).</summary>
    public ExamForecastDto? Forecast { get; set; }
}

/// <summary>🆕 (đợt 46) Đếm bằng chứng — xem LearningEvidence.</summary>
public class EvidenceSummaryDto
{
    /// <summary>Lần ĐẦU gặp câu — chỉ những lần này đi vào mức nắm.</summary>
    public int FirstExposures { get; set; }
    /// <summary>Gặp lại sau ≥ 1 ngày — đi vào mô hình trí nhớ và "thuộc đáp án".</summary>
    public int DelayedRepeats { get; set; }
    /// <summary>Gặp lại trong ngày (vừa xem đáp án) — không tính là bằng chứng.</summary>
    public int SameDayRepeats { get; set; }
    public int TotalAttempts { get; set; }
    /// <summary>Lượt được tính vào chuỗi điểm (trượt liên tiếp, xu hướng, chững): bỏ bài làm lại, lần nộp lại, lượt kiểm.</summary>
    public int ChainAttempts { get; set; }
    public int TotalRepeats => DelayedRepeats + SameDayRepeats;
}

/// <summary>🆕 (đợt 46) Xem GuessAnalysis.</summary>
public class GuessSummaryDto
{
    public int RapidAnswers { get; set; }
    public int RapidCorrect { get; set; }
    public double ChancePercent { get; set; }
    public bool LooksLikeGuessing { get; set; }
    public bool LooksFluent { get; set; }
    public double RapidAccuracyPercent => RapidAnswers == 0 ? 0 : Math.Round(100.0 * RapidCorrect / RapidAnswers, 0);
}

/// <summary>🆕 (đợt 46) Xem ExamForecast.</summary>
public class ExamForecastDto
{
    /// <summary>Điểm dự báo (0–100) và khoảng 95%.</summary>
    public double Expected { get; set; }
    public double Low { get; set; }
    public double High { get; set; }
    /// <summary>Phần đề (theo tỉ trọng câu đã gặp) nằm ở chủ đề ĐỦ chứng cứ — thấp thì dự báo mang tính tham khảo.</summary>
    public double CoveragePercent { get; set; }
    /// <summary>Chủ đề mà nếu đưa lên mức vững (70%) thì điểm dự báo tăng nhiều nhất.</summary>
    public string? BestTopic { get; set; }
    public double BestTopicGain { get; set; }
    public bool IsReliable => CoveragePercent >= 60;
}
public class TopicStatDto
{
    public string Topic { get; set; } = string.Empty;

    /// <summary>Tỉ lệ đúng THÔ (số câu đúng / tổng câu). Giữ nguyên để đối chiếu và để những
    /// nơi gọi cũ không phải sửa — nhưng KHÔNG nên dùng nó để kết luận, xem các trường dưới.</summary>
    public double AccuracyPercent { get; set; }

    public int TotalQuestions { get; set; }
    public int CorrectCount { get; set; }

    // ── 🆕 (2026-09-18, đợt 15) Ước lượng có khoảng tin cậy — xem MasteryEstimate ──────────

    /// <summary>Tỉ lệ sau khi TRỪ MAY RỦI (đoán bừa) và có TRỌNG SỐ THỜI GIAN.</summary>
    public double AdjustedPercent { get; set; }

    /// <summary>Cận dưới khoảng tin cậy 95%.</summary>
    public double LowerBound { get; set; }

    /// <summary>Cận trên khoảng tin cậy 95%. Đây mới là con số dùng để KẾT LUẬN "yếu".</summary>
    public double UpperBound { get; set; }

    /// <summary>Cỡ mẫu hiệu dụng: mớ chứng cứ này tương đương bao nhiêu câu làm hôm nay.</summary>
    public double EffectiveCount { get; set; }

    /// <summary>Câu chữ mô tả độ chắc chắn ("dữ liệu còn mỏng", "khá chắc chắn"…).</summary>
    public string Confidence { get; set; } = "chưa có dữ liệu";

    /// <summary>Đủ chứng cứ để nói gì chưa. Chưa đủ ⇒ giao diện phải nói "chưa rõ", không tô đỏ.</summary>
    public bool IsConfident { get; set; }

    // ── 🆕 (2026-09-18, đợt 15) Năng lực theo mô hình Rasch ──────────────────────────────

    /// <summary>
    /// θ — năng lực trên thang logit, CÙNG THANG với độ khó câu hỏi (Question.CalibratedDifficulty).
    ///
    /// Vì sao cần: tỉ lệ đúng thô đo LẪN hai thứ — trình độ người học và độ khó đề. Bài thích
    /// ứng cố tình đẩy người giỏi về ~70% đúng, nên càng giỏi càng bị đẩy sát ngưỡng "cần ôn".
    /// θ tháo gỡ đúng chỗ đó: nó trả lời "trình độ bao nhiêu", độc lập với đề đã ra.
    /// </summary>
    public double AbilityTheta { get; set; }

    /// <summary>Sai số chuẩn của θ. Càng nhỏ càng chắc.</summary>
    public double AbilityError { get; set; }

    /// <summary>
    /// θ quy về "dự đoán đúng bao nhiêu % nếu gặp câu ĐỘ KHÓ TRUNG BÌNH" — con số duy nhất
    /// trong nhóm này nên đưa ra cho người học. Không bao giờ hiện logit thô lên màn hình.
    /// </summary>
    public double PredictedPercent { get; set; }

    /// <summary>
    /// Xếp loại.
    ///
    /// 🔧 (2026-09-18) Đổi hẳn cách quyết định: trước đây so tỉ lệ thô với 40/70, nên sai hai
    /// câu là bị tô đỏ "Yếu", còn người tung đồng xu ở câu Đúng/Sai (50% = không biết gì) lại
    /// được tô xanh "Tốt". Nay:
    ///   • Chưa đủ chứng cứ ⇒ "Chưa rõ" (xám) — nói thật là chưa biết, thay vì đoán bừa.
    ///   • Gọi là yếu chỉ khi CẬN TRÊN của khoảng cũng dưới ngưỡng, tức đến ước lượng lạc quan
    ///     nhất cũng không đạt.
    ///   • Gọi là tốt khi CẬN DƯỚI đã vượt ngưỡng.
    /// 🔧 (2026-11-30, đợt 46) Luật nằm ở MasteryEstimate.LevelOf — dùng chung với hồ sơ điểm yếu và kế hoạch học — và
    /// tách mức "Khá" cũ làm hai: "Khá" (ước lượng ≥ 70%, chỉ là chưa chắc chắn) và "Chưa chắc" (ước lượng DƯỚI 70%, khoảng
    /// vắt qua ngưỡng). Trước đây 6/10 câu (47% sau khi trừ may rủi) và 10/10 cùng nhận "Khá" màu xanh.
    /// </summary>
    public string Level => MasteryEstimate.LevelOf(IsConfident, AdjustedPercent, LowerBound, UpperBound);

    /// <summary>
    /// Màu của mức. 🔧 (đợt 46) "Chưa rõ" trả "gray" (trước là "grey" — không có lớp .badge-grey nào, nhãn rơi về kiểu
    /// mặc định); "Chưa chắc" là "blue" — thông tin, cần thêm câu mới để chốt; "Khá" và "Tốt" cùng xanh lá, khác chữ.
    /// </summary>
    public string LevelColor => Level switch
    {
        "Chưa rõ" => "gray",
        "Yếu" => "red",
        "Cần ôn" => "yellow",
        "Chưa chắc" => "blue",
        _ => "green"
    };

    /// <summary>🆕 (đợt 46) Cần ôn — CÙNG định nghĩa với hồ sơ điểm yếu (MasteryEstimate.IsWeak): đủ chứng cứ và ước lượng &lt; 70%.</summary>
    public bool NeedsWork => IsConfident && AdjustedPercent < MasteryEstimate.MasteryThreshold;

    // ── 🆕 (2026-11-30, đợt 46) Bằng chứng và trí nhớ ─────────────────────────────────────────────────────────────

    /// <summary>Số lần gặp LẠI câu cũ sau ≥ 1 ngày (không tính vào mức nắm, chỉ vào trí nhớ).</summary>
    public int RepeatAnswers { get; set; }
    public int RepeatCorrect { get; set; }
    /// <summary>Số lần làm lại ngay trong ngày — bỏ hẳn, không là bằng chứng.</summary>
    public int IgnoredRepeats { get; set; }
    /// <summary>Số câu (lần đầu) trả lời nhanh hơn thời gian đọc đề — tính nhẹ đi một nửa trong ước lượng.</summary>
    public int RapidAnswers { get; set; }
    /// <summary>Xác suất đoán trúng trung bình của các câu chủ đề (0–1).</summary>
    public double MeanChance { get; set; }
    /// <summary>Lần gần nhất gặp câu của chủ đề.</summary>
    public DateTime? LastSeenUtc { get; set; }
    /// <summary>Trí nhớ ước tính hôm nay (0–100) theo FSRS — null khi chưa có lần ôn nào.</summary>
    public double? RetentionPercent { get; set; }
    /// <summary>Còn bao nhiêu ngày thì trí nhớ tụt dưới 70% (0 = đã dưới).</summary>
    public double? DaysUntilForget { get; set; }
    public int MemoryReviews { get; set; }

    /// <summary>Câu mô tả trí nhớ — null khi chưa có số liệu.</summary>
    public string? MemoryText => RetentionPercent is not double r ? null
        : DaysUntilForget is 0 ? $"Trí nhớ ước còn ~{r:0}% — đã đến lúc ôn lại"
        : DaysUntilForget is double d && d < 3 ? $"Trí nhớ ước còn ~{r:0}% — nên ôn trong {Math.Max(1, Math.Ceiling(d)):0} ngày tới"
        : $"Trí nhớ ước còn ~{r:0}%";

    // ── 🆕 (2026-09-20, đợt 17) Cổng an toàn để ĐƯA θ RA MÀN HÌNH ────────────────────────
    //
    // θ được tính từ đợt 15 nhưng chưa bao giờ hiện ra. Lý do không hiện thẳng: AbilityTheta
    // LUÔN có giá trị, kể cả khi người học chưa trả lời câu nào thuộc chủ đề đó — lúc ấy nó
    // bằng 0 vì tiên nghiệm N(0,1), tức "đúng mức trung bình". Hiện thẳng con số đó lên màn
    // hình là nói với người chưa làm bài rằng họ ở mức trung bình: một lời khẳng định bịa ra
    // từ chỗ không có dữ liệu, đúng loại sai lầm mà cả đợt 15 đi sửa.

    /// <summary>
    /// Ngưỡng sai số chuẩn của θ để dám nói ra thành lời.
    ///
    /// Vì sao 0,7: sai số bằng 1/√(thông tin), mà phần tiên nghiệm đã cho sẵn 1 đơn vị thông
    /// tin nên khi CHƯA CÓ CÂU NÀO sai số đúng bằng 1,0. Mỗi câu góp nhiều nhất 0,25 đơn vị,
    /// nên xuống dưới 0,7 cần khoảng năm câu có độ khó gần với trình độ người học. Dưới mức
    /// đó, khoảng tin cậy của θ rộng tới mức "giỏi" và "yếu" đều nằm gọn trong đó.
    /// </summary>
    public const double NguongSaiSoNangLuc = 0.7;

    /// <summary>
    /// Có đủ căn cứ để nói về năng lực chưa. Đòi CẢ HAI điều kiện: đủ chứng cứ theo khoảng
    /// Wilson (IsConfident) VÀ sai số của θ đủ nhỏ. Hai thứ này đo hai chuyện khác nhau —
    /// Wilson đo lượng chứng cứ, sai số θ đo chuyện các câu đã làm có RẢI ĐÚNG quanh trình độ
    /// người học không. Làm 30 câu dễ như nhau thì Wilson rất chắc chắn mà θ vẫn mù mờ.
    /// </summary>
    public bool AbilityIsReliable => IsConfident && AbilityError < NguongSaiSoNangLuc && TotalQuestions > 0;

    /// <summary>
    /// Dự đoán % đúng nếu gặp câu ĐỘ KHÓ TRUNG BÌNH — chỉ có giá trị khi đủ tin cậy, ngược lại
    /// trả về null để giao diện buộc phải xử lý trường hợp "chưa biết" thay vì lỡ in ra số 50%.
    /// </summary>
    public double? AbilityPredicted => AbilityIsReliable ? Math.Round(PredictedPercent, 0) : null;

    /// <summary>
    /// Câu chữ đưa ra màn hình. Cố tình KHÔNG bao giờ in logit: θ là ngôn ngữ của mô hình.
    ///
    /// Điều câu này nói mà tỉ lệ đúng thô không nói được: bài thích ứng luôn kéo người học về
    /// quanh 70% đúng, nên người giỏi làm đề khó và người yếu làm đề dễ có thể cùng ra 70%.
    /// So trên câu độ khó trung bình mới tách được hai người đó ra.
    /// </summary>
    public string AbilityText => !AbilityIsReliable
        ? "Chưa đủ dữ liệu để ước lượng trình độ — cần thêm vài câu ở nhiều mức độ khó."
        : string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Với câu ở độ khó trung bình, dự đoán bạn làm đúng khoảng {0:0}%.", PredictedPercent);

    /// <summary>
    /// So năng lực với tỉ lệ đúng đã hiệu chỉnh, để nói ra điều mà mỗi con số riêng lẻ giấu đi:
    /// chênh lệch lớn nghĩa là ĐỘ KHÓ của đề đang bóp méo tỉ lệ đúng.
    ///
    /// Ngưỡng 12 điểm: dưới mức đó chênh lệch chủ yếu do làm tròn và do cỡ mẫu, nói ra chỉ gây
    /// nhiễu. Trả null khi không đáng nói — giao diện không hiện gì cả.
    /// </summary>
    public string? AbilityVsAccuracyNote
    {
        get
        {
            if (!AbilityIsReliable) return null;
            var chenh = PredictedPercent - AdjustedPercent;
            if (Math.Abs(chenh) < 12) return null;
            return chenh > 0
                ? "Tỉ lệ đúng của bạn thấp hơn trình độ thật — đề bạn gặp ở chủ đề này khó hơn mức trung bình."
                : "Tỉ lệ đúng của bạn cao hơn trình độ thật — đề bạn gặp ở chủ đề này dễ hơn mức trung bình.";
        }
    }

    /// <summary>Dòng mô tả gọn cho giao diện: "46% (khoảng 28–63%, 50 câu)".</summary>
    public string RangeText => TotalQuestions == 0
        ? "chưa có dữ liệu"
        : string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0:0}% (khoảng {1:0}–{2:0}%, {3} câu · {4})",
            AdjustedPercent, LowerBound, UpperBound, TotalQuestions, Confidence);
}
/// <summary>♻️ EduRAG: Giữ nguyên format (Priority, Emoji, Title, Action) từ AIService.</summary>
public class SuggestionDto
{
    public int Priority { get; set; }
    public string Emoji { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string PatternName { get; set; } = string.Empty;
}