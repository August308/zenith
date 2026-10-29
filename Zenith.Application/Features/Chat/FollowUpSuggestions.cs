namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Sinh 3 CÂU HỎI TIẾP THEO từ đúng cuộc trao đổi vừa xong.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Rào cản lớn nhất của một trợ lý học tập không phải là chất lượng câu trả lời, mà là NGƯỜI
/// HỌC KHÔNG BIẾT HỎI GÌ TIẾP. Đây không phải suy đoán: nó là hệ quả trực tiếp của việc đang
/// học một chủ đề mình chưa nắm — chưa biết thì chưa biết mình chưa biết gì. Một ô nhập trống
/// trơn sau câu trả lời đầu tiên là chỗ phần lớn phiên chat kết thúc.
///
/// Ba gợi ý bấm được biến một câu hỏi lẻ thành một mạch tìm hiểu, và quan trọng hơn: chúng
/// được sinh từ NGỮ CẢNH TÀI LIỆU của chính người học, nên luôn là câu hỏi mà hệ thống chắc
/// chắn trả lời được từ tài liệu — chứ không dẫn họ ra ngoài phạm vi rồi trả lời "tài liệu
/// không đề cập".
///
/// ━━ VÌ SAO LÀ MỘT LỜI GỌI RIÊNG, KHÔNG GỘP VÀO CÂU TRẢ LỜI ━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cách rẻ hơn là bảo mô hình gắn thêm phần "Gợi ý:" vào cuối câu trả lời chính. Đã cân nhắc
/// và loại, vì hai lý do:
///   ① Nó làm bẩn chính câu trả lời: người dùng sao chép câu trả lời sẽ dính theo cả phần gợi
///      ý, và bộ nhớ đệm ngữ nghĩa sẽ lưu cả cái đuôi đó.
///   ② Phần đuôi phải được cắt ra bằng cách dò chuỗi trong lúc STREAMING — tức là vừa hiện
///      chữ vừa đoán xem đã tới phần gợi ý chưa. Chỉ cần mô hình đổi cách viết tiêu đề một
///      chút là phần gợi ý hiện thẳng ra giữa câu trả lời.
/// Gọi riêng SAU khi người học đã đọc xong thì độ trễ không ai cảm nhận được, và nếu lời gọi
/// đó hỏng thì đơn giản là không có gợi ý — câu trả lời chính không hề bị ảnh hưởng.
/// </summary>
public static class FollowUpSuggestions
{
    /// <summary>Số gợi ý hiển thị. Ba là vừa: đủ hướng để chọn, chưa đủ nhiều để thành một bài đọc.</summary>
    public const int Count = 3;

    /// <summary>
    /// Độ dài tối đa của một gợi ý. Gợi ý dài hơn thế không đọc lướt được, mà đọc lướt được
    /// mới là toàn bộ mục đích của nó.
    /// </summary>
    public const int MaxLength = 90;

    /// <summary>Ngắn hơn mức này thì không phải câu hỏi ("Tại sao?", "Còn gì nữa").</summary>
    public const int MinLength = 12;

    /// <summary>Cắt bớt câu trả lời trước khi đưa vào lời nhắc — chỉ cần biết vừa nói về gì.</summary>
    public const int MaxAnswerChars = 1200;

    /// <summary>
    /// Dựng lời nhắc. Viết KHÔNG DẤU cùng lý do với SystemPrompt của RagPromptBuilder: giảm
    /// rủi ro lỗi mã hoá khi chuỗi đi qua nhiều lớp HTTP/JSON của OpenRouter.
    /// </summary>
    public static string BuildPrompt(string question, string answer)
    {
        var tomTat = answer.Length > MaxAnswerChars ? answer[..MaxAnswerChars] : answer;

        return
            "Sinh vien vua hoi: \"" + question + "\"\n\n" +
            "Cau tra loi da dua ra:\n" + tomTat + "\n\n" +
            "Hay de xuat dung " + Count + " CAU HOI TIEP THEO bang tieng Viet ma sinh vien nen hoi " +
            "de hieu sau hon chu de nay. Yeu cau:\n" +
            "- Moi cau tren MOT dong, bat dau bang dau gach ngang.\n" +
            "- Moi cau duoi " + MaxLength + " ky tu, la CAU HOI hoan chinh, doc len la hieu ngay.\n" +
            "- Bam sat chu de vua trao doi, KHONG lac sang linh vuc khac.\n" +
            "- KHONG lap lai cau hoi ma sinh vien vua hoi.\n" +
            "- KHONG viet gi khac ngoai " + Count + " dong do.";
    }

    /// <summary>
    /// Bóc danh sách câu hỏi từ văn bản mô hình trả về.
    ///
    /// Mô hình gần như không bao giờ tuân thủ định dạng một cách tuyệt đối: khi thì thêm dòng
    /// "Đây là 3 câu hỏi gợi ý:", khi thì đánh số "1." thay vì gạch ngang, khi thì bọc trong
    /// dấu sao của Markdown. Hàm này chấp nhận mọi biến thể đó thay vì đòi hỏi đúng một dạng —
    /// vì phía bên kia là một mô hình ngôn ngữ, không phải một API có hợp đồng.
    ///
    /// Trả về danh sách RỖNG nếu không bóc được gì. Rỗng là trạng thái hợp lệ: giao diện chỉ
    /// đơn giản không hiện phần gợi ý, không có lỗi nào cả.
    /// </summary>
    public static List<string> Parse(string? raw)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(raw)) return result;

        foreach (var line in raw.Split('\n'))
        {
            var text = CleanLine(line);
            if (text.Length < MinLength || text.Length > MaxLength) continue;

            // Phải là CÂU HỎI. Không có dấu hỏi thì rất có thể đó là câu dẫn ("Đây là 3 câu
            // hỏi gợi ý:") chứ không phải một gợi ý thật.
            if (!text.EndsWith('?')) continue;

            // Chống trùng lặp không phân biệt hoa thường — mô hình hay lặp lại ý bằng cách
            // diễn đạt gần giống, và hai chip gần như y hệt nhau trông rất cẩu thả.
            if (result.Any(x => string.Equals(x, text, StringComparison.OrdinalIgnoreCase))) continue;

            result.Add(text);
            if (result.Count >= Count) break;
        }

        return result;
    }

    /// <summary>
    /// Bóc bỏ mọi thứ trang trí ở đầu dòng: gạch ngang, dấu chấm đầu dòng, số thứ tự, và dấu
    /// sao/gạch dưới của Markdown.
    /// </summary>
    private static string CleanLine(string line)
    {
        var text = line.Trim();
        if (text.Length == 0) return string.Empty;

        // Bỏ ký hiệu đầu dòng
        while (text.Length > 0 && (text[0] == '-' || text[0] == '*' || text[0] == '+' || text[0] == '•'))
            text = text[1..].TrimStart();

        // Bỏ số thứ tự dạng "1." hoặc "1)"
        var digits = 0;
        while (digits < text.Length && char.IsDigit(text[digits])) digits++;
        if (digits > 0 && digits < text.Length && (text[digits] == '.' || text[digits] == ')'))
            text = text[(digits + 1)..].TrimStart();

        // Bỏ nhấn mạnh Markdown bao quanh cả dòng
        text = text.Trim('*', '_', '"', '“', '”', ' ');

        return text.Trim();
    }
}
