using Zenith.Application.Features.Chat;

namespace Zenith.Application.Features.Practice;

/// <summary>
/// 🆕 (2026-09-02, đợt 3) Phần tính toán thuần của việc "ôn đúng chủ đề đang yếu".
///
/// ━━ Ý TƯỞNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cách sinh quiz cũ nhét NGUYÊN CẢ tài liệu vào lời nhắc rồi cắt ở ký tự thứ 6000 — nghĩa là
/// mô hình gần như luôn chỉ nhìn thấy phần đầu tài liệu. Muốn ôn chủ đề nằm ở chương 7 thì
/// gần như không có cơ hội nào.
///
/// Ở đây làm ngược lại: dùng chính bộ máy tìm kiếm từ khoá BM25 sẵn có của RAG để CHỌN RA vài
/// đoạn nói đúng về chủ đề đó, rồi mới đưa cho mô hình. Cùng một hạn mức ký tự, nhưng toàn bộ
/// hạn mức đó nói về thứ cần ôn.
///
/// ━━ VÌ SAO DÙNG BM25 CHỨ KHÔNG DÙNG VECTOR ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chủ đề ở đây là một CHUỖI NGẮN do chính mô hình đặt ra trước đó ("Giao thức TCP", "Mô hình
/// OSI"), tức gần như luôn trùng nguyên văn với chữ trong tài liệu. Đó đúng là điểm mạnh của
/// khớp từ khoá và là điểm yếu của embedding (vector của "RFC 793" gần như trùng "RFC 791" —
/// xem giải thích trong Bm25Ranker). Thêm nữa, BM25 chạy hoàn toàn trong bộ nhớ: không tốn
/// lượt gọi API, không hỏng khi Cohere hết hạn mức, và test được bằng dữ liệu tĩnh.
/// </summary>
public static class TargetedPractice
{
    /// <summary>Số đoạn tài liệu tối đa đưa vào lời nhắc.</summary>
    public const int MaxPassages = 8;

    /// <summary>
    /// Hạn mức ký tự. Đặt bằng đúng ngưỡng cắt trong GeminiAiService (6000) — nếu để cao hơn
    /// thì phần vượt bị cắt lặng lẽ ở tầng dưới và những đoạn xếp hạng cuối coi như bị vứt bỏ
    /// mà không ai biết.
    /// </summary>
    public const int MaxContentChars = 6000;

    /// <summary>Số câu hỏi của một bài ôn nhắm chủ đề. Ngắn có chủ ý — xem QuizTitle.</summary>
    public const int QuestionCount = 8;

    /// <summary>Số flashcard sinh ra cho một chủ đề.</summary>
    public const int FlashcardCount = 10;

    /// <summary>
    /// Chuẩn hoá tên chủ đề: bỏ khoảng trắng thừa, gộp khoảng trắng liên tiếp.
    ///
    /// Bắt buộc phải chuẩn hoá vì chuỗi này là KHOÁ NỐI của cả vòng lặp: nhãn topic trong DB
    /// được so sánh bằng chuỗi khi gom nhóm. "Giao thức  TCP" (hai dấu cách) và "Giao thức TCP"
    /// là hai chủ đề khác nhau đối với Dictionary, dù mắt người đọc thấy y hệt.
    /// </summary>
    public static string NormalizeTopic(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Chung";
        var parts = raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", parts);
    }

    /// <summary>
    /// Ghép các đoạn đã chọn thành nội dung cho lời nhắc, tôn trọng hạn mức ký tự.
    ///
    /// Ghép NGUYÊN ĐOẠN, và khi đoạn kế tiếp không còn vừa thì DỪNG chứ không cắt ngang. Cắt
    /// giữa chừng tạo ra một mẩu câu cụt ở cuối lời nhắc, và mô hình rất hay bám vào chính mẩu
    /// cụt đó để sinh ra một câu hỏi vô nghĩa. Ngoại lệ duy nhất: đoạn ĐẦU TIÊN dài quá hạn
    /// mức thì buộc phải cắt, vì trả về chuỗi rỗng còn tệ hơn.
    /// </summary>
    public static string BuildFocusContent(IReadOnlyList<string> passages, int maxChars = MaxContentChars)
    {
        if (passages.Count == 0 || maxChars <= 0) return string.Empty;

        const string separator = "\n\n---\n\n";
        var sb = new System.Text.StringBuilder();

        foreach (var passage in passages)
        {
            if (string.IsNullOrWhiteSpace(passage)) continue;

            var them = sb.Length == 0 ? passage : separator + passage;
            if (sb.Length + them.Length > maxChars)
            {
                if (sb.Length > 0) break;                       // đã có nội dung ⇒ dừng cho gọn
                return passage[..Math.Min(passage.Length, maxChars)];   // đoạn đầu quá dài ⇒ đành cắt
            }
            sb.Append(them);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Tên bài quiz ôn tập. Có tiền tố cố định để người học phân biệt được ngay trong danh
    /// sách quiz đâu là bài họ tự tạo, đâu là bài hệ thống đề xuất theo điểm yếu.
    /// </summary>
    public static string QuizTitle(string topic) => $"Ôn tập: {NormalizeTopic(topic)}";

    /// <summary>
    /// Từ khoá dùng để tìm đoạn. Ngoài bản thân chủ đề, KHÔNG thêm gì khác — mở rộng truy vấn
    /// bằng từ đồng nghĩa nghe thì hay nhưng sẽ kéo về đoạn của chủ đề lân cận, và bài ôn lại
    /// hoá ra kiểm tra thứ người học không hề yếu.
    /// </summary>
    public static List<string> KeywordsFor(string topic)
        => VietnameseText.ExtractKeywords(NormalizeTopic(topic), maxKeywords: 8);
}
