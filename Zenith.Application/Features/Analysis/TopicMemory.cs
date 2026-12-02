using Zenith.Application.Features.Flashcards;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) TRÍ NHỚ THEO CHỦ ĐỀ bằng chính bộ máy FSRS của phần Flashcard — dự báo QUÊN thay vì đợi quên rồi
/// mới phát hiện. Hàm thuần, "bây giờ" là tham số.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hai luật cũ về quên đều là luật thời gian cứng: yếu tố "Quên" đòi đúng nhiều → nghỉ ≥ 7 ngày → sai nhiều (tức là chỉ
/// nhận ra SAU khi đã quên), còn gợi ý "Đã lâu không ôn" bật cho mọi chủ đề quá 7 ngày, bất kể chủ đề đó đã được ôn giãn
/// cách bao nhiêu lần. FSRS trả lời đúng câu cần hỏi: với lịch sử ôn này, HÔM NAY còn nhớ được bao nhiêu phần, và bao
/// lâu nữa thì tụt dưới mức an toàn. Đó cũng là con số "sao mờ dần" của bản đồ Thiên đỉnh.
///
/// ━━ CÁCH QUY ĐỔI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Coi chủ đề là MỘT "thẻ"; mỗi lượt làm bài có câu của chủ đề là một lần ôn. Mức chấm của lần ôn lấy từ tỉ lệ đúng ĐÃ
/// TRỪ MAY RỦI của các câu chủ đề trong lượt đó: ≥ 75% Good, ≥ 50% Hard, còn lại Again. Lần gặp lại trong ngày (vừa xem
/// đáp án) bị bỏ — ôn bằng đáp án vừa nhìn thấy không làm trí nhớ bền thêm.
/// Đây là phép xấp xỉ có chủ đích (FSRS được thiết kế cho một thẻ, không cho một nhóm câu) và được nói rõ như vậy trong
/// báo cáo; độ lệch dự báo của nó được đo bằng ModelEvaluation như mọi mô hình khác của trang này.
/// </summary>
public static class TopicMemory
{
    /// <summary>Dưới mức này coi là "sắp quên" — thấp hơn mức 90% của lịch flashcard vì đây là cảnh báo, không phải lịch.</summary>
    public const double SafeRetention = 0.7;

    public sealed record State(double Stability, double Retrievability, DateTime? LastReviewUtc, int Reviews,
        double? DaysUntilUnsafe, bool LastReviewGood)
    {
        public static readonly State None = new(0, 0, null, 0, null, false);
        public bool HasData => Reviews > 0 && LastReviewUtc.HasValue;
        /// <summary>Phần trăm còn nhớ (0–100), làm tròn — con số hiển thị.</summary>
        public double RetentionPercent => Math.Round(Retrievability * 100, 0);
    }

    /// <summary>Mức chấm FSRS của một lần ôn từ tỉ lệ đúng đã trừ may rủi.</summary>
    public static FlashcardRating RatingFor(double adjustedAccuracy)
        => adjustedAccuracy >= 0.75 ? FlashcardRating.Good
         : adjustedAccuracy >= 0.5 ? FlashcardRating.Hard
         : FlashcardRating.Again;

    /// <summary>Một câu trả lời đưa vào mô hình trí nhớ. Các câu cùng <see cref="AtUtc"/> thuộc cùng một lượt (một "lần ôn").</summary>
    public readonly record struct Review(DateTime AtUtc, bool Correct, double Chance);

    /// <summary>Trí nhớ hiện tại của một chủ đề từ các lần gặp câu của nó (thứ tự bất kỳ). Bỏ lần gặp lại trong ngày.</summary>
    public static State For(IEnumerable<LearningEvidence.Item>? topicItems, DateTime nowUtc, double[]? parameters = null)
        => For(topicItems?.Where(i => !i.IsSameDayRepeat).Select(i => new Review(i.AtUtc, i.Correct, i.Chance)), nowUtc, parameters);

    /// <summary>Trí nhớ từ các câu trả lời đã lọc sẵn. Gom theo thời điểm nộp: mỗi lượt làm bài là một lần ôn.</summary>
    public static State For(IEnumerable<Review>? reviews, DateTime nowUtc, double[]? parameters = null)
    {
        if (reviews is null) return State.None;
        var phien = reviews.GroupBy(r => r.AtUtc).OrderBy(g => g.Key).ToList();
        if (phien.Count == 0) return State.None;

        var nho = new FsrsScheduler.CardMemory(0, 0, FsrsState.New, 0, 0);
        DateTime? lanTruoc = null;
        var tot = false;
        foreach (var g in phien)
        {
            var cham = RatingFor(AdjustedAccuracy(g.ToList()));
            var kq = FsrsScheduler.Review(nho, cham, lanTruoc, g.Key, parameters);
            nho = new FsrsScheduler.CardMemory(kq.Stability, kq.Difficulty, kq.State, kq.Repetitions, kq.Lapses);
            lanTruoc = g.Key;
            tot = cham >= FlashcardRating.Good;
        }

        var troi = Math.Max(0, (nowUtc - lanTruoc!.Value).TotalDays);
        var r = FsrsScheduler.Retrievability(troi, nho.Stability, parameters);
        return new State(nho.Stability, r, lanTruoc, phien.Count, DaysUntil(nho.Stability, troi, parameters), tot);
    }

    /// <summary>Tỉ lệ đúng đã trừ may rủi của một nhóm câu (0–1).</summary>
    public static double AdjustedAccuracy(IReadOnlyCollection<Review> items)
    {
        if (items.Count == 0) return 0;
        var p = items.Count(i => i.Correct) / (double)items.Count;
        var c = Math.Clamp(items.Average(i => i.Chance), 0, 0.9);
        return Math.Clamp((p - c) / (1 - c), 0, 1);
    }

    /// <summary>
    /// Còn bao nhiêu ngày nữa thì trí nhớ tụt dưới <see cref="SafeRetention"/>. Giải ngược R(t) = (1 + F·t/S)^D:
    /// t* = S/F · (R*^(1/D) − 1). Đã dưới mức an toàn ⇒ 0.
    /// </summary>
    public static double? DaysUntil(double stability, double elapsedDays, double[]? parameters = null)
    {
        if (stability <= 0) return null;
        var d = FsrsScheduler.DecayOf(parameters);
        var f = FsrsScheduler.FactorFor(d);
        var tSao = stability / f * (Math.Pow(SafeRetention, 1.0 / d) - 1);
        return Math.Max(0, Math.Round(tSao - elapsedDays, 1));
    }
}
