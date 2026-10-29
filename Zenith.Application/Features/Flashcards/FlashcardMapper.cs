using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Flashcards;

/// <summary>
/// 🆕 (2026-09-01) Gom một chỗ duy nhất việc dựng FlashcardDto từ thực thể.
///
/// VÌ SAO TÁCH RA: có BA nơi cùng dựng DTO này (GetFlashcardsQuery, GetDueFlashcardQuery,
/// RateFlashcardCommand). Trước khi nâng cấp, cả ba đều copy-paste 7 dòng gán giống nhau —
/// giờ DTO có thêm 7 trường FSRS nữa (trong đó có 2 trường phải TÍNH chứ không phải gán
/// thẳng: Retrievability và PreviewIntervals), nên copy-paste ba bản gần như chắc chắn sẽ
/// lệch nhau: chỉ cần một nơi quên tính PreviewIntervals là nút bấm hiện "1 ngày" cho cả 4
/// mức, và không ai nhận ra vì trang vẫn chạy bình thường.
///
/// ⚠️ Dùng tên đầy đủ Zenith.Domain.Entities.Flashcard vì trùng tên với NAMESPACE
/// Zenith.Application.Common.DTOs.Flashcard — viết tắt sẽ gây lỗi mơ hồ khi biên dịch.
/// </summary>
public static class FlashcardMapper
{
    /// <param name="parameters">
    /// 🆕 (2026-09-02, đợt 4) Bộ tham số RIÊNG của người học (🔧 đợt 27: 21 số FSRS-6; bộ 19 số FSRS-5 cũ vẫn nhận), hoặc null để dùng bộ mặc
    /// định. Bắt buộc phải truyền vào tận đây: con số xem trước trên 4 nút bấm phải khớp
    /// CHÍNH XÁC với khoảng cách mà RateFlashcardCommand sẽ tính khi người học bấm. Lệch
    /// nhau thì nút hứa "15 ngày" mà bấm xong lại thành "9 ngày" — người dùng mất niềm tin
    /// vào toàn bộ phần hiển thị này, và đây đúng là loại lỗi không ai phát hiện trong lúc
    /// phát triển vì cả hai con số đều "trông hợp lý".
    /// </param>
    public static FlashcardDto ToDto(
        Zenith.Domain.Entities.Flashcard card,
        DateTime nowUtc,
        string? documentTitle = null,
        double[]? parameters = null)
    {
        // Thẻ cũ chưa từng ôn theo FSRS thì quy đổi tạm từ dữ liệu SM-2 để con số xem trước
        // trên nút bấm vẫn có nghĩa ngay lần đầu, thay vì hiện toàn "1 ngày".
        var memory = card.Stability > 0
            ? new FsrsScheduler.CardMemory(card.Stability, card.Difficulty, card.State, card.Repetitions, card.Lapses)
            : FsrsScheduler.FromLegacySm2(card.Interval, card.EaseFactor, card.Repetitions);

        var elapsedDays = card.LastReviewAt.HasValue
            ? (nowUtc - card.LastReviewAt.Value).TotalDays
            : 0;

        return new FlashcardDto
        {
            Id            = card.Id,
            Front         = card.Front,
            Back          = card.Back,
            NextReviewAt  = card.NextReviewAt,
            // 🆕 (2026-09-28, đợt 18) Tính MỘT lần theo mốc `now` truyền vào, thay cho thuộc tính
            // tự gọi đồng hồ trong DTO — xem FlashcardDto.IsDueToday để biết vì sao.
            IsDueToday    = card.NextReviewAt <= nowUtc,
            Interval      = card.Interval,
            EaseFactor    = card.EaseFactor,
            Repetitions   = card.Repetitions,
            DocumentTitle = documentTitle,

            Stability     = card.Stability,
            Difficulty    = card.Difficulty,
            State         = card.State,
            LastReviewAt  = card.LastReviewAt,
            Lapses        = card.Lapses,

            // Chưa ôn lần nào ⇒ chưa có gì để quên ⇒ coi như còn nhớ 100%.
            // 🔧 (2026-10-22, đợt 27) Tính theo bộ tham số CỦA NGƯỜI NÀY: từ FSRS-6 mỗi bộ có độ dốc
            // đường quên riêng, nên "% còn nhớ" hiển thị phải cùng đường với lịch ôn đã hẹn — nếu
            // không, thẻ đến hạn có thể hiện 80% với người này và 70% với người kia dù cùng S, t.
            Retrievability = card.LastReviewAt.HasValue
                ? FsrsScheduler.Retrievability(elapsedDays, memory.Stability, parameters)
                : 1.0,

            PreviewIntervals = FsrsScheduler.PreviewIntervals(memory, card.LastReviewAt, nowUtc, parameters)
        };
    }
}
