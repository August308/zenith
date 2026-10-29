using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

public interface IChatRepository : IRepository<ChatSession>
{
    Task<IReadOnlyList<ChatSession>> GetSessionsByUserAsync(Guid userId, CancellationToken ct = default);
    Task<ChatSession> GetOrCreateSessionAsync(Guid userId, Guid? documentId, CancellationToken ct = default);

    /// <summary>🆕 (2026-10-07, đợt 23) Phiên hỏi đáp trên cả một khoá học (ChatSession.CourseId).</summary>
    Task<ChatSession> GetOrCreateCourseSessionAsync(Guid userId, Guid courseId, string courseTitle, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(Guid sessionId, CancellationToken ct = default);
    Task AddMessageAsync(ChatMessage message, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-01) Lấy N tin nhắn GẦN NHẤT của một phiên, trả về theo thứ tự thời gian
    /// TĂNG dần (cũ → mới) để ghép thẳng vào prompt.
    ///
    /// Vì sao không dùng GetMessagesAsync rồi cắt: hàm đó tải TOÀN BỘ lịch sử phiên. Một
    /// phiên chat dài vài trăm tin nhắn thì mỗi lượt hỏi lại kéo hết ngần ấy dòng lên chỉ để
    /// lấy 6 dòng cuối — lãng phí thấy rõ, và nằm ngay trên đường đi của yêu cầu người dùng
    /// đang chờ (mốc NF-P-02 là 8 giây cho cả lượt).
    /// </summary>
    Task<IReadOnlyList<ChatMessage>> GetRecentMessagesAsync(Guid sessionId, int limit, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Các báo cáo kiểm chứng bám nguồn (ChatMessage.GroundednessJson)
    /// của những câu trả lời THẬT gần đây, mọi người dùng — cho bảng số đo ở /admin/eval.
    /// Chỉ trả chuỗi JSON, không trả nội dung tin nhắn: trang quản trị cần con số, không cần
    /// (và không nên) đọc hội thoại của người học.
    /// </summary>
    Task<IReadOnlyList<string>> GetRecentGroundednessAsync(DateTime sinceUtc, int max, CancellationToken ct = default);
}
