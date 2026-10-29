using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// Phiên hội thoại RAG giữa user và AI.
/// ♻️ EduRAG: ChatSession schema, TotalMessages pattern từ RagController.
/// 🆕 Zenith: DocumentId nullable (chat có thể không gắn với doc cụ thể).
///            Title để user đặt tên session.
/// </summary>
public class ChatSession : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid? DocumentId { get; set; }                             // Nullable — chat general hoặc chat về doc
    public string Title { get; set; } = "Cuộc hội thoại mới";
    public int TotalMessages { get; set; } = 0;                      // ♻️ EduRAG pattern
    public DateTime? LastActiveAt { get; set; }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Chế độ SOCRATIC: AI không đưa đáp án ngay mà hỏi ngược dẫn dắt.
    ///
    /// ━━ VÌ SAO LƯU Ở PHIÊN CHỨ KHÔNG PHẢI Ở TỪNG TIN NHẮN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Dẫn dắt kiểu Socratic chỉ có nghĩa khi kéo dài qua NHIỀU LƯỢT: hỏi, nghe người học trả
    /// lời, dựa vào chỗ họ hiểu sai mà hỏi tiếp. Bật/tắt giữa chừng một cuộc hội thoại sẽ tạo
    /// ra thứ tệ nhất của cả hai: nửa đầu úp mở, nửa sau đưa thẳng đáp án, người học không
    /// hiểu vì sao trợ lý đổi tính. Gắn với phiên buộc người dùng chọn một lần, và
    /// ConversationMemory (đã có) tự nhiên trở thành ký ức của mạch dẫn dắt đó.
    ///
    /// ━━ ĐÁNH ĐỔI ĐÃ CÂN NHẮC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Người đang vội cần đáp án ngay sẽ phải mở phiên mới. Chấp nhận được: mở phiên mới là
    /// một cú bấm, còn một trợ lý lúc thế này lúc thế khác thì không sửa được bằng cú bấm nào.
    /// </summary>
    public bool IsSocratic { get; set; } = false;

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Phiên hỏi đáp trên CẢ MỘT KHOÁ HỌC: truy hồi quét mọi tài liệu
    /// đã sẵn sàng của khoá thay vì một tài liệu. Chỉ một trong hai (DocumentId, CourseId) có
    /// giá trị; cả hai null = hỏi trên mọi tài liệu của chính người dùng.
    ///
    /// Cột trần, KHÔNG khai báo khoá ngoại và không có thuộc tính điều hướng: phiên chat không
    /// bao giờ cần nạp kèm khoá học, và khoá học bị xoá thì phiên vẫn phải còn (lịch sử hỏi đáp
    /// là của người học). Khi đó truy hồi không thấy tài liệu nào và trả lời "chưa tìm thấy nội
    /// dung" — đúng nghĩa.
    /// </summary>
    public Guid? CourseId { get; set; }

    // Navigation
    public User User { get; set; } = null!;
    public Document? Document { get; set; }
    public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
}
