using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// Tin nhắn trong ChatSession.
/// ♻️ EduRAG: RagChatMessage schema, SourcesJson pattern.
/// 🆕 Zenith: Role = enum thay string. SourceChunks thay Sources.
/// SourceChunks: JSON array các DocumentChunk.Id được dùng để generate câu trả lời.
/// </summary>
public class ChatMessage : BaseEntity
{
    public Guid SessionId { get; set; }
    public MessageRole Role { get; set; }                             // ♻️ EduRAG role pattern
    public string Content { get; set; } = string.Empty;
    public string? SourceChunksJson { get; set; }                    // ♻️ EduRAG SourcesJson → JSON ["chunkId1",...]
    public int? TokensUsed { get; set; }                             // Gemini token tracking

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Kết quả kiểm chứng BÁM NGUỒN, dạng JSON.
    ///
    /// ━━ VÌ SAO TÍNH NĂNG NÀY TỒN TẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Trước đợt 5, bằng chứng duy nhất cho việc "AI không bịa" là các chip nguồn dưới câu trả
    /// lời. Nhưng chip nguồn chỉ chứng minh hệ thống ĐÃ TÌM RA những đoạn đó — không chứng
    /// minh câu trả lời thật sự DÙNG chúng. Một mô hình hoàn toàn có thể bỏ qua ngữ cảnh và
    /// trả lời bằng kiến thức nội tại của nó, mà giao diện vẫn hiện đủ chip nguồn như thường.
    ///
    /// Trường này lưu kết quả đối chiếu TỪNG MỆNH ĐỀ trong câu trả lời với các đoạn đã truy
    /// hồi, để người học thấy rõ chỗ nào có trong tài liệu và chỗ nào là AI suy luận thêm.
    ///
    /// ━━ VÌ SAO JSON CHỨ KHÔNG PHẢI BẢNG RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Không bao giờ cần truy vấn, lọc hay tổng hợp theo từng mệnh đề — chúng luôn được đọc
    /// và ghi TRỌN GÓI cùng tin nhắn, và chỉ có nghĩa trong ngữ cảnh tin nhắn đó. Cùng lập
    /// luận với SourceChunksJson ngay trên và với FsrsParametersJson ở bảng Users.
    ///
    /// NULL = chưa kiểm chứng (tin nhắn cũ, hoặc lần kiểm chứng bị lỗi — nó là best-effort và
    /// không bao giờ được phép chặn việc lưu câu trả lời).
    /// Xem GroundednessAnalyzer để biết định dạng.
    /// </summary>
    public string? GroundednessJson { get; set; }

    // Navigation
    public ChatSession Session { get; set; } = null!;
}
