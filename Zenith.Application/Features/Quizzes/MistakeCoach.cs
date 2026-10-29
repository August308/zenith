using System.Text;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) DẠY LẠI CÂU SAI — dựng lời nhắc (prompt) hỏi AI xem người học hiểu
/// nhầm ở đâu, thay vì chỉ trưng ra đáp án đúng.
///
/// ━━ VÌ SAO KHÔNG DÙNG Ô "Explanation" SẴN CÓ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Explanation do AI viết lúc SINH câu hỏi, khi chưa biết ai sẽ làm và sẽ chọn nhầm phương án
/// nào. Nó giải thích vì sao đáp án đúng là đúng — hữu ích, nhưng không trả lời câu người học
/// thật sự hỏi trong đầu: "vì sao cái tôi chọn lại sai?". Hai câu hỏi khác nhau, và cái thứ
/// hai mới là chỗ hổng kiến thức nằm.
///
/// ━━ VÌ SAO PHẦN DỰNG PROMPT LÀ HÀM THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Prompt là thứ quyết định chất lượng đầu ra, và nó rất dễ hỏng âm thầm: quên chèn phương án
/// người học đã chọn thì mô hình vẫn trả lời trôi chảy — chỉ là trả lời sai trọng tâm, không
/// ai phát hiện. Tách ra hàm thuần thì test khoá được đúng những mảnh bắt buộc phải có mặt.
/// </summary>
public static class MistakeCoach
{
    /// <summary>Cắt bớt đoạn tài liệu đính kèm: prompt dài không làm câu trả lời hay hơn, chỉ tốn hạn mức và chậm.</summary>
    public const int MaxExcerpt = 1200;

    /// <summary>Trần độ dài câu trả lời — giữ cho nó là một lời giảng ngắn, không thành bài luận.</summary>
    public const int MaxAnswer = 1200;

    public const string SystemPrompt =
        "Bạn là gia sư người Việt, giảng ngắn gọn và thẳng vào chỗ hiểu nhầm. " +
        "Luôn trả lời bằng tiếng Việt, tối đa 5 câu, không chào hỏi, không nhắc lại đề bài. " +
        "Cấu trúc: (1) chỗ hiểu nhầm nằm ở đâu, (2) vì sao phương án người học chọn sai, " +
        "(3) một mẹo ngắn để lần sau không sai lại. Nếu người học bỏ trống thì giảng lại khái niệm cốt lõi.";

    /// <summary>
    /// Dựng prompt. <paramref name="selected"/> rỗng nghĩa là BỎ TRỐNG — nói rõ điều đó cho mô
    /// hình thay vì để nó đoán, vì "không trả lời" và "trả lời sai" cần hai lời giảng khác nhau.
    /// </summary>
    public static string BuildPrompt(
        QuestionType type, string question, IReadOnlyList<string>? options,
        string correctAnswer, string? selected, string? topic, string? excerpt)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Câu hỏi: " + question.Trim());
        if (!string.IsNullOrWhiteSpace(topic)) sb.AppendLine("Chủ đề: " + topic!.Trim());

        if (type != QuestionType.FillInBlank && options is { Count: > 0 })
        {
            sb.AppendLine("Các phương án:");
            // o có thể là null: OptionsJson là chuỗi tự do trong cơ sở dữ liệu và "[\"A\", null]"
            // vẫn giải mã thành công thành ["A", null]. Không lọc thì NullReferenceException ở đây
            // trả về lỗi 500 trần, phá vỡ nguyên tắc "mọi đường hỏng đều ra Result.Failure có chữ".
            foreach (var o in options) if (!string.IsNullOrWhiteSpace(o)) sb.AppendLine("- " + o!.Trim());
        }

        sb.AppendLine("Đáp án đúng: " + correctAnswer.Trim());
        sb.AppendLine(string.IsNullOrWhiteSpace(selected)
            ? "Người học ĐỂ TRỐNG, không chọn phương án nào."
            : "Người học đã chọn: " + MotDong(selected!));

        if (!string.IsNullOrWhiteSpace(excerpt))
        {
            var trich = excerpt!.Trim();
            if (trich.Length > MaxExcerpt) trich = trich[..MaxExcerpt].TrimEnd() + "…";
            sb.AppendLine("Trích tài liệu gốc (chỉ dùng để đối chiếu, đừng chép lại):");
            sb.AppendLine(trich);
        }

        sb.Append("Hãy giảng cho người học vì sao họ sai.");
        return sb.ToString();
    }

    /// <summary>
    /// 🔧 (2026-09-15) Ép về MỘT DÒNG. Prompt này dùng nhãn đầu dòng ("Đáp án đúng:", "Người học
    /// đã chọn:") và lời hệ thống bảo mô hình tin các nhãn đó. Ô điền-khuyết là chữ tự do, nên
    /// người học gõ xuống dòng rồi tự viết "Đáp án đúng: B" là giả mạo được chính những nhãn ấy.
    /// Bỏ ký tự xuống dòng thì mọi thứ họ gõ chỉ còn nằm gọn trong đúng một nhãn.
    /// </summary>
    private static string MotDong(string s)
        => s.Replace('\r', ' ').Replace('\n', ' ').Trim();

    /// <summary>
    /// Dọn câu trả lời của mô hình: bỏ khoảng trắng thừa, cắt nếu quá dài.
    /// Rỗng ⇒ null để nơi gọi hiện thông báo "chưa giảng được" thay vì một khung trống.
    /// </summary>
    public static string? Sanitize(string? raw)
    {
        var s = (raw ?? string.Empty).Trim();
        if (s.Length == 0) return null;
        if (s.Length > MaxAnswer) s = s[..MaxAnswer].TrimEnd() + "…";
        return s;
    }
}
