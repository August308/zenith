using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// Chunk văn bản từ tài liệu — đơn vị indexing vào Qdrant.
/// ♻️ EduRAG: Giữ nguyên schema DocumentChunk.
/// Mỗi chunk: ~500 tokens, overlap 50 tokens với chunk liền kề.
/// QdrantPointId dùng để xóa/update vector khi document bị xóa.
/// </summary>
public class DocumentChunk : BaseEntity
{
    public Guid DocumentId { get; set; }
    public int ChunkIndex { get; set; }                               // Vị trí thứ tự trong document
    public string Content { get; set; } = string.Empty;              // Raw text của chunk

    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) CONTEXTUAL RETRIEVAL — một hai câu "đoạn này nằm ở đâu, nói về gì" trong
    /// toàn bộ tài liệu, do AI viết lúc đánh chỉ mục (xem Features/Documents/ContextualRetrieval).
    ///
    /// Tách cột riêng thay vì dán vào <see cref="Content"/>: câu ngữ cảnh chỉ để TÌM (đi vào vector
    /// nhúng và vào BM25), còn thứ người học đọc, AI trích dẫn và chip "Đoạn #7" mở ra vẫn phải là
    /// chữ gốc của tài liệu — trộn vào thì mọi trích dẫn có thêm một câu tài liệu không hề viết.
    /// null = đoạn được đánh chỉ mục trước đợt 27 (bấm "Xử lý lại" để có), hoặc AI không viết được.
    /// </summary>
    public string? Context { get; set; }
    public string? QdrantPointId { get; set; }                       // UUID trong Qdrant collection
    public int TokenCount { get; set; }

    // Navigation
    public Document Document { get; set; } = null!;
}
