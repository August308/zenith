using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Kho dữ liệu cho ghi chú tài liệu.
/// </summary>
public interface IDocumentNoteRepository : IRepository<DocumentNote>
{
    /// <summary>
    /// Toàn bộ ghi chú của một người trên một tài liệu, sắp theo số thứ tự đoạn rồi tới thời
    /// điểm tạo. Đây là truy vấn nóng nhất của tính năng — trình đọc gọi nó ở MỌI lần mở trang.
    ///
    /// Lấy TẤT CẢ chứ không phân trang theo trang đang đọc: một tài liệu hiếm khi có quá vài
    /// chục ghi chú, mà lấy hết thì bảng ghi chú bên cạnh trình đọc hiện được đầy đủ và người
    /// học nhảy được tới bất kỳ ghi chú nào mà không cần tải lại.
    /// </summary>
    Task<IReadOnlyList<DocumentNote>> GetByDocumentAsync(Guid userId, Guid documentId, CancellationToken ct = default);

    /// <summary>
    /// Đếm ghi chú theo từng đoạn — chỉ để hiện chấm đánh dấu cạnh mỗi đoạn.
    /// Trả về Dictionary(ChunkIndex → số ghi chú).
    /// </summary>
    Task<IReadOnlyDictionary<int, int>> CountByChunkAsync(Guid userId, Guid documentId, CancellationToken ct = default);
}
