using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Biến CÂU LÀM SAI thành flashcard.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đây là vòng lặp thứ hai của hệ thống, song song với vòng "yếu chủ đề → ôn chủ đề" ở đợt 3
/// nhưng ở mức CHI TIẾT HƠN HẲN: vòng kia làm việc ở cấp chủ đề ("bạn yếu Giao thức TCP"),
/// vòng này làm việc ở cấp TỪNG CÂU ("bạn không nhớ cửa sổ trượt dùng để làm gì").
///
/// Trước đợt này, một câu làm sai chỉ để lại đúng hai dấu vết: một dòng đỏ trên trang Kết quả
/// mà người học đọc lướt qua, và một điểm phần trăm trong thống kê chủ đề. Bản thân KIẾN THỨC
/// bị hổng thì không được đưa vào bất kỳ lịch ôn nào — nghĩa là gần như chắc chắn sẽ sai lại
/// đúng câu đó ở lần kiểm tra sau.
///
/// Chuyển nó thành flashcard đưa nó vào thẳng lịch ôn ngắt quãng FSRS, nơi nó sẽ được hỏi lại
/// đúng vào lúc sắp quên. Đó là toàn bộ khác biệt giữa "biết mình sai" và "sửa được cái sai".
///
/// ━━ VÌ SAO KHÔNG TỰ ĐỘNG HOÀN TOÀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đã cân nhắc việc tự tạo thẻ ngay khi nộp bài, và loại: người học làm một bài 30 câu sai 20
/// câu sẽ đột nhiên có 20 thẻ mới đến hạn ngay hôm đó mà không hề yêu cầu. Bộ thẻ là thứ họ
/// phải cảm thấy mình làm chủ; đổ đầy nó tự động là cách nhanh nhất khiến người ta bỏ luôn
/// phần flashcard. Nên đây là MỘT CÚ BẤM có chủ đích trên trang Kết quả.
/// </summary>
public static class MistakeFlashcards
{
    /// <summary>Ký hiệu thay cho chỗ trống khi chuyển câu điền khuyết thành mặt trước thẻ.</summary>
    public const string BlankDisplay = "……";

    /// <summary>Trần số thẻ tạo trong một lần bấm — xem giải thích ở phần chú thích lớp.</summary>
    public const int MaxCardsPerAttempt = 20;

    /// <summary>
    /// Mặt TRƯỚC của thẻ = chính câu hỏi đã làm sai.
    ///
    /// Với câu điền khuyết, ba dấu gạch dưới "___" được thay bằng dấu chấm lửng: "___" là ký
    /// hiệu của ô nhập liệu trong màn làm bài, còn ở mặt thẻ thì không có ô nào để nhập —
    /// giữ nguyên sẽ trông như lỗi hiển thị.
    /// </summary>
    public static string BuildFront(QuestionType type, string content)
    {
        var text = (content ?? string.Empty).Trim();
        return type == QuestionType.FillInBlank
            ? text.Replace(QuestionQualityValidator.BlankMarker, BlankDisplay)
            : text;
    }

    /// <summary>
    /// Mặt SAU = đáp án đúng, kèm phần giải thích nếu có.
    ///
    /// Kèm giải thích là điểm mấu chốt: một tấm thẻ chỉ ghi "B. Cửa sổ trượt" dạy được đúng
    /// một phản xạ nhớ máy móc. Có thêm câu giải thích thì lần ôn nào cũng là một lần đọc lại
    /// LÝ DO, và đó mới là thứ giúp trả lời được câu hỏi khác về cùng kiến thức đó.
    /// </summary>
    public static string BuildBack(QuestionType type, string? correctAnswer, string? explanation)
    {
        var answer = AnswerMatcher.DisplayAnswer(type, correctAnswer).Trim();

        // Bỏ nhãn "A. " / "B) " — trên thẻ ôn thì chữ cái lựa chọn hoàn toàn vô nghĩa, thậm
        // chí gây hiểu nhầm là phải nhớ cả vị trí đáp án.
        if (type == QuestionType.MultipleChoice) answer = QuestionQualityValidator.StripLabel(answer);

        if (string.IsNullOrWhiteSpace(explanation)) return answer;
        return answer + "\n\n" + explanation!.Trim();
    }

    /// <summary>
    /// Chọn ra những câu ĐÁNG chuyển thành thẻ từ một lượt làm bài.
    ///
    /// Hàm thuần, nhận thẳng DTO kết quả nên test được mà không cần DB. Ba luật lọc:
    ///   ① Chỉ lấy câu SAI — câu đúng không cần đưa vào lịch ôn khẩn cấp.
    ///   ② Bỏ câu thiếu đáp án đúng (dữ liệu hỏng) — thẻ có mặt sau rỗng thì vô dụng.
    ///   ③ Bỏ trùng NGAY TRONG một lượt: bài thích ứng có thể hỏi lại cùng nội dung ở hai câu
    ///      khác nhau, và hai thẻ y hệt nhau trong cùng bộ là phiền chứ không giúp gì.
    /// </summary>
    public static List<(Guid QuestionId, string Front, string Back, string Topic)> SelectMistakes(
        IEnumerable<QuestionResultDto> questions)
    {
        var result = new List<(Guid, string, string, string)>();
        var daCo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var q in questions)
        {
            if (q.IsCorrect) continue;
            if (string.IsNullOrWhiteSpace(q.CorrectAnswer)) continue;
            if (string.IsNullOrWhiteSpace(q.Content)) continue;

            var front = BuildFront(q.Type, q.Content);
            if (!daCo.Add(front)) continue;

            var back = BuildBack(q.Type, q.CorrectAnswer, q.Explanation);
            if (string.IsNullOrWhiteSpace(back)) continue;

            result.Add((q.QuestionId, front, back, q.Topic));
            if (result.Count >= MaxCardsPerAttempt) break;
        }

        return result;
    }
}
