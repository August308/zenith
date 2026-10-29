using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01) TRÍ NHỚ HỘI THOẠI cho RAG.
///
/// ━━ LỖI THẬT ĐANG ĐƯỢC SỬA ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước nâng cấp, cả hai handler gửi tin nhắn đều embed ĐÚNG chuỗi người dùng vừa gõ, không
/// kèm gì khác. Hệ quả là một cuộc hội thoại rất bình thường thì hỏng ngay ở lượt thứ hai:
///
///     Sinh viên: "Giao thức TCP hoạt động thế nào?"      → tìm đúng, trả lời tốt
///     Sinh viên: "Nó khác UDP ở điểm nào?"               → đem chữ "Nó khác UDP ở điểm nào"
///                                                          đi embed. Vector của "nó" không
///                                                          trỏ tới TCP, Qdrant trả về đoạn
///                                                          lạc đề, hoặc rơi thẳng vào câu
///                                                          "không tìm thấy nội dung liên quan".
///
/// Người dùng thấy đây là lỗi nặng: hệ thống "quên" ngay câu vừa nói. Nhưng nó không hiện ra
/// trong bất kỳ log lỗi nào, vì về mặt kỹ thuật mọi thứ chạy đúng.
///
/// ━━ CÁCH GIẢI: VIẾT LẠI CÂU HỎI THÀNH CÂU ĐỘC LẬP ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước khi embed, nếu câu hỏi PHỤ THUỘC ngữ cảnh thì nhờ chính mô hình viết lại nó thành
/// một câu đứng một mình: "Nó khác UDP ở điểm nào?" → "Giao thức TCP khác giao thức UDP ở
/// điểm nào?". Câu viết lại chỉ dùng để TÌM KIẾM; câu hiển thị cho người dùng vẫn là câu gốc.
///
/// ━━ VÌ SAO PHẢI CÓ CỬA CHẶN HEURISTIC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Viết lại câu tốn thêm MỘT lượt gọi mô hình (thêm tiền, thêm ~1 giây). Đa số câu hỏi vốn đã
/// độc lập ("Tầng vận chuyển gồm những giao thức nào?") — gọi thêm cho những câu đó là lãng
/// phí thuần tuý. <see cref="NeedsContextualization"/> lọc trước bằng luật rẻ tiền, chỉ những
/// câu thực sự có dấu hiệu phụ thuộc mới đi qua mô hình.
///
/// Toàn bộ lớp này là hàm thuần (chỉ dựng chuỗi, không gọi mạng) ⇒ test được bằng xUnit.
/// </summary>
public static class ConversationMemory
{
    /// <summary>
    /// Số LƯỢT gần nhất được đưa vào ngữ cảnh (1 lượt = 1 câu hỏi + 1 câu trả lời).
    /// 3 lượt là đủ để giải nghĩa đại từ mà không thổi phồng prompt; hội thoại học tập hiếm
    /// khi tham chiếu ngược quá xa hơn thế.
    /// </summary>
    public const int MaxHistoryTurns = 3;

    /// <summary>Cắt bớt câu trả lời cũ khi nhét vào prompt — tránh prompt phình theo hội thoại.</summary>
    public const int MaxHistoryCharsPerMessage = 400;

    /// <summary>
    /// Dấu hiệu cho thấy câu hỏi PHỤ THUỘC vào những gì vừa nói: đại từ thay thế, từ chỉ trỏ,
    /// liên từ mở đầu. Đây là các từ mà bản thân chúng không mang nội dung tìm kiếm nào.
    /// </summary>
    private static readonly string[] DependencyMarkers =
    {
        "nó", "chúng", "cái đó", "cái này", "điều đó", "điều này", "vậy", "thế", "đó", "này",
        "còn", "thế còn", "vậy còn", "tại sao", "vì sao", "sao lại", "như vậy", "như thế",
        "ví dụ", "cho ví dụ", "giải thích thêm", "nói rõ hơn", "chi tiết hơn", "tiếp",
        "cụ thể hơn", "khác gì", "khác nhau", "so với", "vậy thì", "thêm nữa", "còn gì"
    };

    /// <summary>
    /// Có cần viết lại câu hỏi không.
    /// Điều kiện: PHẢI có lịch sử (không có thì chẳng có gì để tham chiếu), VÀ câu hỏi hoặc
    /// chứa dấu hiệu phụ thuộc, hoặc quá ngắn (dưới 5 từ) đến mức gần như chắc chắn là câu
    /// hỏi nối tiếp — "Còn UDP?" chỉ 2 từ, tự nó không đủ để tìm kiếm.
    /// </summary>
    public static bool NeedsContextualization(string? question, int historyMessageCount)
    {
        if (historyMessageCount <= 0) return false;
        if (string.IsNullOrWhiteSpace(question)) return false;

        var lower = question.Trim().ToLowerInvariant();

        var wordCount = lower.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (wordCount <= 4) return true;

        foreach (var marker in DependencyMarkers)
        {
            // Bao khoảng trắng hai đầu để "đó" không khớp nhầm bên trong "kích cỡ đóng gói".
            if ((" " + lower + " ").Contains(" " + marker + " ", StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>Một dòng lịch sử đã rút gọn, dùng chung cho cả prompt viết lại lẫn prompt trả lời.</summary>
    public sealed record HistoryTurn(MessageRole Role, string Content);

    /// <summary>
    /// Lấy tối đa <see cref="MaxHistoryTurns"/> lượt gần nhất, cắt bớt từng tin nhắn.
    /// <paramref name="messagesOldestFirst"/> phải sắp theo thời gian tăng dần.
    /// </summary>
    public static List<HistoryTurn> TakeRecentHistory(IEnumerable<HistoryTurn> messagesOldestFirst)
    {
        var all = messagesOldestFirst.ToList();
        var maxMessages = MaxHistoryTurns * 2;                   // mỗi lượt gồm 2 tin nhắn
        var recent = all.Count > maxMessages ? all.Skip(all.Count - maxMessages).ToList() : all;

        return recent
            .Select(m => new HistoryTurn(m.Role, Truncate(m.Content, MaxHistoryCharsPerMessage)))
            .ToList();
    }

    /// <summary>Dựng khối lịch sử dạng chữ, dùng trong prompt.</summary>
    public static string BuildHistoryBlock(IReadOnlyList<HistoryTurn> history)
    {
        if (history.Count == 0) return string.Empty;

        var lines = history.Select(h =>
            (h.Role == MessageRole.User ? "Sinh viên: " : "Trợ lý: ") + h.Content);
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Prompt yêu cầu mô hình viết lại câu hỏi thành câu độc lập.
    /// Viết KHÔNG DẤU có chủ đích, cùng lý do như SystemPrompt trong RagPromptBuilder: giảm
    /// rủi ro lỗi mã hoá khi chuỗi đi qua nhiều lớp HTTP/JSON của OpenRouter.
    /// Ràng buộc quan trọng nhất: CHỈ trả về câu hỏi, không giải thích, không thêm lời dẫn —
    /// vì đầu ra này được dùng thẳng làm truy vấn tìm kiếm, mọi chữ thừa đều là nhiễu.
    /// </summary>
    public static string BuildContextualizationPrompt(IReadOnlyList<HistoryTurn> history, string question)
    {
        var historyBlock = BuildHistoryBlock(history);
        return
            "LICH SU HOI THOAI:\n" + historyBlock + "\n\n" +
            "CAU HOI MOI CUA SINH VIEN: " + question + "\n\n" +
            "Hay viet lai CAU HOI MOI thanh mot cau hoi DOC LAP, tu no du nghia ma khong can doc lich su. " +
            "Thay moi dai tu (no, cai do, vay, the...) bang danh tu cu the lay tu lich su. " +
            "Giu nguyen y dinh cua sinh vien, KHONG tra loi cau hoi, KHONG them giai thich. " +
            "Neu cau hoi von da doc lap thi tra ve nguyen van. " +
            "CHI in ra dung mot cau hoi, khong them gi khac.";
    }

    /// <summary>
    /// System prompt cho lượt viết lại — tách riêng khỏi system prompt trả lời vì hai việc
    /// hoàn toàn khác nhau: một bên bị cấm bịa, một bên chỉ được viết lại chứ không được trả lời.
    /// </summary>
    public const string ContextualizationSystemPrompt =
        "Ban la bo phan viet lai cau hoi cua mot he thong tim kiem. " +
        "Nhiem vu duy nhat: bien cau hoi phu thuoc ngu canh thanh cau hoi doc lap. " +
        "Khong tra loi, khong binh luan, chi in ra cau hoi da viet lai.";

    /// <summary>
    /// Làm sạch đầu ra của mô hình. Mô hình đôi khi vẫn thêm lời dẫn ("Câu hỏi viết lại:") hoặc
    /// bọc trong ngoặc kép dù đã bị cấm — nên phải phòng thủ, không tin đầu ra thô.
    /// Nếu kết quả rỗng, quá dài bất thường (mô hình đi trả lời thay vì viết lại), hoặc dài
    /// gấp hơn 6 lần câu gốc thì TRẢ VỀ CÂU GỐC: viết lại hỏng thì tìm kiếm bằng câu gốc vẫn
    /// còn dùng được, chứ tìm bằng cả một đoạn văn thì chắc chắn hỏng.
    /// </summary>
    public static string SanitizeRewritten(string? aiOutput, string originalQuestion)
    {
        if (string.IsNullOrWhiteSpace(aiOutput)) return originalQuestion;

        var text = aiOutput.Trim();

        // Bỏ lời dẫn kiểu "Câu hỏi viết lại: ..." nếu có
        var colonIndex = text.IndexOf(':');
        if (colonIndex > 0 && colonIndex < 40 && !text.AsSpan(0, colonIndex).Contains('?'))
            text = text[(colonIndex + 1)..].Trim();

        text = text.Trim('"', '\'', '`', ' ', '\n', '\r');

        // Mô hình trả nhiều dòng ⇒ lấy dòng đầu tiên có nội dung
        var firstLine = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        if (!string.IsNullOrWhiteSpace(firstLine)) text = firstLine;

        if (string.IsNullOrWhiteSpace(text)) return originalQuestion;
        if (text.Length > 400) return originalQuestion;
        if (originalQuestion.Length > 0 && text.Length > originalQuestion.Length * 6 + 60) return originalQuestion;

        return text;
    }

    private static string Truncate(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        text = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }
}
