namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Interface cho Qdrant vector database service.
/// 🆕 Zenith: C# Qdrant.Client trực tiếp — EduRAG dùng Python để quản lý Qdrant.
/// Collection name: "zenith_documents", vector size: 1024 (Cohere embed-v4.0 output_dimension —
/// 🔧 (2026-08-25) trước đây ghi 768/text-embedding-004, đã đổi provider embedding sang Cohere,
/// và Cohere embed-v4.0 chỉ hỗ trợ output_dimension ∈ {256,512,1024,1536}, không có 768).
/// </summary>
public interface IVectorService
{
    /// <summary>
    /// Upsert vector vào Qdrant collection.
    /// Payload: {"documentId", "chunkIndex", "content", "userId"}
    /// </summary>
    Task UpsertAsync(string pointId, float[] vector, Dictionary<string, object> payload, CancellationToken ct = default);

    /// <summary>
    /// Tìm kiếm top-K vectors gần nhất theo cosine similarity.
    /// Filter theo documentId để chỉ search trong document của user.
    /// </summary>
    /// <param name="userId">
    /// 🆕 (2026-09-01) LỖ HỔNG ĐÃ VÁ: trước đây tham số này không tồn tại, nên khi người dùng
    /// mở chat KHÔNG gắn tài liệu cụ thể (documentId = null) thì truy vấn quét TOÀN BỘ
    /// collection — nghĩa là đoạn tài liệu của những người dùng KHÁC có thể lọt vào ngữ cảnh
    /// và bị mô hình đọc thành câu trả lời. Không hiện ra trong log vì về mặt kỹ thuật truy
    /// vấn vẫn chạy đúng. Payload của mỗi điểm đã sẵn có trường "userId" (xem
    /// DocumentProcessingJob) nên chỉ cần thêm một điều kiện lọc là chặn được.
    /// Truyền null nghĩa là không giới hạn — chỉ dùng cho tác vụ quản trị/chẩn đoán.
    /// </param>
    Task<IReadOnlyList<VectorSearchResult>> SearchAsync(float[] queryVector, int topK = 5, Guid? documentId = null, Guid? userId = null, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Tìm trong MỘT NHÓM tài liệu — phục vụ hỏi đáp trên cả khoá học.
    ///
    /// Không lọc theo userId: tài liệu của một khoá có thể do nhiều Admin tải lên. Hàng rào bảo
    /// mật ở đây là CHÍNH danh sách <paramref name="documentIds"/>, do RagRetrievalService dựng
    /// sau khi đã kiểm quyền đọc từng tài liệu.
    ///
    /// ⚠️ Danh sách RỖNG phải trả về rỗng, KHÔNG được hiểu là "không lọc": một bộ lọc rỗng gửi
    /// xuống Qdrant sẽ quét toàn bộ collection của mọi người dùng — đúng lỗ hổng mà tham số
    /// userId của <see cref="SearchAsync"/> sinh ra để vá.
    /// </summary>
    Task<IReadOnlyList<VectorSearchResult>> SearchInDocumentsAsync(float[] queryVector, int topK, IReadOnlyCollection<Guid> documentIds, CancellationToken ct = default);

    /// <summary>Xóa vector khi document bị xóa.</summary>
    Task DeleteAsync(IEnumerable<string> pointIds, CancellationToken ct = default);

    /// <summary>Kiểm tra Qdrant đang chạy không — dùng cho health check.</summary>
    Task<bool> IsHealthyAsync(CancellationToken ct = default);
}

/// <summary>Kết quả tìm kiếm vector từ Qdrant.</summary>
public record VectorSearchResult(
    string PointId,
    double Score,
    string Content,
    Guid DocumentId,
    int ChunkIndex
);
