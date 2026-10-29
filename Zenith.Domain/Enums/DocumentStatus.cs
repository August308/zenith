namespace Zenith.Domain.Enums;

/// <summary>
/// Trạng thái xử lý tài liệu trong pipeline RAG.
/// Gộp VectorIndexStatus (EduRAG) vào 1 enum — đơn giản hơn, ít join hơn.
/// </summary>
public enum DocumentStatus
{
    Uploading   = 0,   // Đang upload lên Cloudinary
    Processing  = 1,   // Hangfire job đang chunk + embed + upsert Qdrant
    Ready       = 2,   // Index xong, sẵn sàng cho RAG chat
    Failed      = 3    // Lỗi trong quá trình xử lý
}
