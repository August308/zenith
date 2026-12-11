namespace Zenith.Application.Common.DTOs.Chat;

/// <summary>
/// 🆕 (2026-08-27) Kết quả bước chuẩn bị của chat streaming — mọi thứ đã sẵn sàng để bắt đầu
/// đẩy từng chữ ra client, gói lại thành 1 object để controller không phải biết gì về RAG.
/// </summary>
public class ChatStreamPreparation
{
    /// <summary>Session thật đã được xác thực/khởi tạo ở bước Prepare.</summary>
    public Guid SessionId { get; set; }

    /// <summary>
    /// Câu hỏi của người dùng — CỐ TÌNH chưa lưu DB ở bước Prepare, mà mang theo tới bước
    /// Finalize để lưu CÙNG LÚC với câu trả lời.
    ///
    /// ⚠️ Đây là điểm mấu chốt tránh lỗi TIN NHẮN BỊ LẶP: nếu Prepare lưu ngay câu hỏi rồi
    /// streaming hỏng, client sẽ lùi về /chat/send và endpoint đó lưu câu hỏi LẦN NỮA — người
    /// dùng thấy câu hỏi của mình xuất hiện 2 lần trong lịch sử. Để cả 2 tin nhắn cùng được
    /// lưu ở Finalize thì luồng streaming trở thành "được ăn cả, ngã về không": hỏng giữa
    /// chừng ⇒ không lưu gì ⇒ đường dự phòng chạy lại từ đầu hoàn toàn sạch sẽ.
    /// </summary>
    public string UserMessageContent { get; set; } = string.Empty;

    /// <summary>
    /// Thời điểm người dùng bấm gửi. Lưu lại để tin nhắn câu hỏi giữ đúng mốc thời gian thật,
    /// thay vì mốc lúc AI trả lời xong (có thể lệch hàng chục giây).
    /// </summary>
    public DateTime AskedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Prompt gửi cho model. Null nghĩa là không cần gọi AI (dùng <see cref="DirectAnswer"/>).</summary>
    public string? Prompt { get; set; }

    public string? SystemPrompt { get; set; }

    /// <summary>
    /// Câu trả lời cố định khi không tìm được đoạn nào đủ liên quan — client vẫn nhận qua cùng
    /// một luồng SSE (hiển thị luôn 1 lần) để không phải xử lý 2 kiểu phản hồi khác nhau.
    /// </summary>
    public string? DirectAnswer { get; set; }

    /// <summary>Chỉ số các đoạn tài liệu đã dùng — hiển thị dưới bong bóng chat.</summary>
    public List<string> SourceChunks { get; set; } = new();

    /// <summary>True khi cần gọi model sinh văn bản (có đủ ngữ cảnh).</summary>
    public bool RequiresAi => !string.IsNullOrEmpty(Prompt);

    // ── 🆕 (2026-09-01, đợt 2) Dữ liệu phục vụ bộ nhớ đệm ngữ nghĩa ─────────────────────

    /// <summary>
    /// Vector của câu hỏi, mang từ bước Prepare sang bước Finalize.
    ///
    /// Vì sao phải mang theo: bộ đệm lấy vector câu hỏi làm khoá so sánh, nhưng câu TRẢ LỜI
    /// thì mãi tới Finalize (sau khi stream xong) mới có đủ. Không mang theo thì Finalize
    /// phải embed lại câu hỏi lần nữa — tốn thêm một lượt gọi Cohere cho đúng cùng một câu.
    /// </summary>
    public float[]? QueryVector { get; set; }

    /// <summary>
    /// Khoá phạm vi bộ đệm (xem SemanticAnswerCache). Từ đợt 23 là mã tài liệu HOẶC mã khoá học
    /// (RagRetrievalService.CacheScopeOf) — tên thuộc tính giữ nguyên để không phải đổi nơi dùng.
    /// </summary>
    public Guid? DocumentId { get; set; }

    /// <summary>
    /// True khi <see cref="DirectAnswer"/> lấy TỪ bộ đệm, chứ không phải câu dự phòng
    /// "chưa tìm thấy nội dung liên quan". Finalize dựa vào cờ này để không ghi đè lại chính
    /// mục vừa đọc ra.
    /// </summary>
    public bool AnswerCameFromCache { get; set; }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 25) True khi luồng chữ từ AI bị ĐỨT GIỮA CHỪNG (mất mạng, AI lỗi) nhưng
    /// đã kịp nhận được một phần câu trả lời.
    ///
    /// Vì sao cần cờ này: phần chữ dở dang vẫn được LƯU vào lịch sử chat (để người học còn đọc
    /// được thứ đã hiện trên màn hình), nhưng tuyệt đối KHÔNG được đưa vào bộ nhớ đệm ngữ nghĩa.
    /// Trước đợt này nó bị đệm luôn, nên trong 30 phút sau ai hỏi câu na ná sẽ nhận lại đúng câu
    /// trả lời cụt đó mà không có cách nào biết là nó cụt.
    /// </summary>
    public bool AnswerIncomplete { get; set; }

    /// <summary>
    /// 🆕 (2026-12-10, đợt 52) Kết quả của cổng phân loại tin nhắn (ChatIntentGate) cho câu hỏi này.
    /// Blocked = true ⇒ <see cref="DirectAnswer"/> là câu trả lời mẫu, bước Prepare đã bỏ qua toàn bộ truy hồi;
    /// FinalizeAsync dựa vào đây để không đệm câu trả lời mẫu và để ghi dự đoán vào nhật ký hoạt động.
    /// Null = handler được dựng không kèm cổng (test cũ dựng tay).
    /// </summary>
    public Zenith.Application.Features.Chat.Intent.ChatIntentVerdict? Intent { get; set; }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) NỘI DUNG các đoạn đã đưa vào prompt, đúng thứ tự.
    ///
    /// Khác với SourceChunks ở trên — cái đó chỉ là các THAM CHIẾU dạng "docId:chunkIndex" để
    /// dựng chip nguồn bấm được. Việc kiểm chứng bám nguồn cần chính VĂN BẢN để đối chiếu với
    /// từng mệnh đề trong câu trả lời, mà lúc Finalize chạy thì bước truy hồi đã xong từ lâu.
    ///
    /// Giữ lại ở đây thay vì truy vấn lại cơ sở dữ liệu: đây đúng là những đoạn mô hình ĐÃ
    /// NHÌN THẤY. Đọc lại từ cơ sở dữ liệu có thể ra nội dung khác nếu tài liệu vừa được đánh
    /// chỉ mục lại giữa chừng, và khi đó ta sẽ kiểm chứng câu trả lời với một ngữ cảnh mà nó
    /// chưa từng được cho xem — kết luận sẽ sai một cách khó hiểu.
    ///
    /// Rỗng khi câu trả lời đi qua đường DirectAnswer (trúng đệm, hoặc không đủ ngữ cảnh);
    /// khi đó không có gì để kiểm chứng, và đó là hành vi đúng.
    /// </summary>
    public List<string> RetrievedContents { get; set; } = new();

    /// <summary>
    /// 🆕 (2026-09-15, đợt 14) Dấu vết truy hồi cho bảng "vì sao AI trả lời vậy".
    ///
    /// Mang từ bước Prepare (nơi duy nhất còn nhìn thấy các điểm số) sang bước Finalize để
    /// gửi kèm khung "done" của SSE. Null nghĩa là không dựng được — trang chat vẫn chạy bình
    /// thường, chỉ là không có bảng; đây là dữ liệu chẩn đoán, không phải nội dung câu trả lời.
    /// </summary>
    public Zenith.Application.Features.Chat.RetrievalExplain.Trace? Explain { get; set; }
}
