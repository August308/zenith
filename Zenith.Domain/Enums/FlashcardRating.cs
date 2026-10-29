namespace Zenith.Domain.Enums;

/// <summary>
/// Rating của user sau khi xem flashcard — dùng cho FSRS v5 algorithm.
/// Ảnh hưởng trực tiếp đến EaseFactor và Interval của lần ôn tiếp theo.
/// </summary>
public enum FlashcardRating
{
    Again = 1,   // Quên hoàn toàn → Interval reset về 1 ngày
    Hard  = 2,   // Nhớ nhưng khó → Interval tăng chậm
    Good  = 3,   // Nhớ bình thường → Interval tăng chuẩn
    Easy  = 4    // Nhớ dễ dàng → Interval tăng nhanh, EaseFactor++
}
