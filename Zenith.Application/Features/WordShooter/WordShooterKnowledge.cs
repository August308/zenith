using Zenith.Domain.Enums;

namespace Zenith.Application.Features.WordShooter;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Quyết định một thẻ chơi game có phải thẻ người học ĐÃ NẮM CHẮC.
///
/// ━━ DÙNG ĐỂ LÀM GÌ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Thẻ đã vững thì cho rơi nhanh hơn, thẻ chưa chắc thì được thêm thời gian (xem
/// <see cref="WordShooterRules.FallSeconds"/>). Đây là chỗ game thích ứng theo TỪNG NGƯỜI HỌC
/// thay vì chỉ theo số ván đã chơi — và Zenith đã có sẵn dữ liệu đó trong lịch FSRS nên không
/// cần đoán.
///
/// ━━ VÌ SAO GHÉP BẰNG CHỮ, KHÔNG BẰNG KHOÁ NGOẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Thẻ game và flashcard là hai bảng khác nhau, sinh ra từ hai lượt gọi AI khác nhau, nên không
/// có khoá nào nối chúng. Thêm một cột FlashcardId vào WordPackItem cũng không giải quyết: lúc
/// sinh bộ thẻ, flashcard tương ứng có thể chưa tồn tại — và thường là chưa.
///
/// Nên ghép bằng nội dung đã chuẩn hoá. Đây là phép ghép GẦN ĐÚNG, và phải chấp nhận cả hai
/// chiều sai:
///   • Ghép trượt (thẻ đã vững mà không nhận ra) ⇒ thẻ rơi chậm hơn cần thiết. Vô hại.
///   • Ghép nhầm (hai thẻ khác nhau cùng đáp án "TCP") ⇒ thẻ rơi nhanh hơn cần thiết. Cũng chỉ
///     làm ván khó hơn một chút, không làm sai điểm và không sai dữ liệu học tập nào.
/// Vì cả hai chiều sai đều nhẹ, phép ghép gần đúng là đủ ở đây. Nếu hệ quả nặng hơn — ví dụ nếu
/// nó quyết định lịch ôn — thì không được làm thế này.
///
/// Lớp THUẦN: thời gian truyền vào, không đọc đồng hồ.
/// </summary>
public static class WordShooterKnowledge
{
    /// <summary>
    /// Số ngày ổn định tối thiểu để coi là "đã nắm chắc".
    ///
    /// 21 ngày ≈ thẻ đã qua ba đến bốn lần ôn thành công. Đặt thấp hơn (7 ngày) thì thẻ vừa học
    /// hôm qua đã bị coi là vững và rơi nhanh — người học gặp lại đúng thứ mình chưa chắc ở chế
    /// độ khó nhất, tức game phạt họ vì mới học.
    /// </summary>
    public const double MinStabilityDays = 21.0;

    /// <summary>Một flashcard, thu gọn về đúng phần cần để quyết định.</summary>
    /// <param name="Front">Mặt trước.</param>
    /// <param name="Back">Mặt sau.</param>
    /// <param name="State">Trạng thái FSRS.</param>
    /// <param name="Stability">S (ngày) của FSRS.</param>
    public readonly record struct CardState(string? Front, string? Back, FsrsState State, double Stability);

    /// <summary>
    /// Dựng tập các ĐÁP ÁN (đã chuẩn hoá) mà người học đã nắm chắc.
    ///
    /// Trả về tập thay vì hàm tra từng thẻ: tầng gọi có vài chục thẻ và vài trăm flashcard, nên
    /// quét một lượt rồi tra O(1) là đúng, còn quét lại toàn bộ flashcard cho từng thẻ là O(n·m).
    /// </summary>
    /// <remarks>
    /// Lấy CẢ Front lẫn Back vào tập, vì không biết trước AI đặt đáp án ở mặt nào: flashcard sinh
    /// ra là "thuật ngữ → định nghĩa" (đáp án ở Front) nhưng thẻ tạo từ câu sai lại là "câu hỏi →
    /// đáp án" (đáp án ở Back).
    ///
    /// Bỏ qua chuỗi dưới 3 ký tự: mặt flashcard ngắn như vậy gần như luôn là rác, và đưa vào tập
    /// thì mọi thẻ game có đáp án một ký tự bị coi là đã vững.
    /// </remarks>
    public static HashSet<string> BuildKnownSet(IEnumerable<CardState> cards)
    {
        var tap = new HashSet<string>(StringComparer.Ordinal);

        foreach (var c in cards)
        {
            // CHỈ thẻ đang ở trạng thái Review: New/Learning là thẻ chưa qua vòng nào, còn
            // Relearning nghĩa là người học VỪA QUÊN nó — coi thẻ vừa quên là "đã vững" thì game
            // cho nó rơi nhanh hơn đúng lúc người ta cần nhiều thời gian nhất.
            if (c.State != FsrsState.Review) continue;
            if (c.Stability < MinStabilityDays) continue;

            Them(tap, c.Front);
            Them(tap, c.Back);
        }

        return tap;
    }

    private static void Them(HashSet<string> tap, string? s)
    {
        var chuan = WordShooterRules.Normalize(s);
        if (chuan.Length >= 3) tap.Add(chuan);
    }

    /// <summary>Thẻ game này có nằm trong diện "đã nắm chắc" hay không.</summary>
    public static bool IsKnown(HashSet<string> knownSet, string? answer)
    {
        var a = WordShooterRules.Normalize(answer);
        return a.Length >= 3 && knownSet.Contains(a);
    }
}
