using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Kho dữ liệu ghi chú tài liệu.
/// </summary>
public class DocumentNoteRepository : BaseRepository<DocumentNote>, IDocumentNoteRepository
{
    public DocumentNoteRepository(AppDbContext db) : base(db) { }

    /// <summary>
    /// AsNoTracking vì đường đọc này chỉ để hiển thị; việc sửa/xoá ghi chú đi qua GetByIdAsync
    /// (có theo dõi) nên không mất gì. Thứ tự lọc và sắp khớp đúng chỉ mục ghép
    /// (UserId, DocumentId, ChunkIndex) nên SQL Server dùng được chỉ mục cho cả WHERE lẫn
    /// ORDER BY, không phải sắp xếp lại trong bộ nhớ.
    /// </summary>
    public async Task<IReadOnlyList<DocumentNote>> GetByDocumentAsync(
        Guid userId, Guid documentId, CancellationToken ct = default)
        => await _set.AsNoTracking()
            .Where(n => n.UserId == userId && n.DocumentId == documentId)
            .OrderBy(n => n.ChunkIndex)
            .ThenBy(n => n.CreatedAt)
            .ToListAsync(ct);
}
