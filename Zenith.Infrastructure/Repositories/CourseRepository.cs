using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

/// <summary>🆕 (2026-11-25, đợt 45) Xem ICourseRepository — đếm trong SQL thay cho kéo hai bảng về bộ nhớ.</summary>
public class CourseRepository : BaseRepository<Course>, ICourseRepository
{
    public CourseRepository(AppDbContext db) : base(db) { }

    public async Task<IReadOnlyDictionary<Guid, CourseCatalogCounts>> GetCatalogCountsAsync(CancellationToken ct = default)
    {
        // Hai câu GROUP BY nhỏ thay vì một câu JOIN: JOIN Documents × Enrollments nhân số dòng lên (khoá 10 tài liệu,
        // 200 học viên ⇒ 2.000 dòng chỉ để đếm). Mỗi câu ở đây trả về tối đa một dòng cho mỗi khoá.
        // Tài liệu đếm MỌI trạng thái, đúng như bản cũ (docs.Count(d => d.CourseId == c.Id)) — trang danh mục không lọc.
        var taiLieu = await _db.Documents.AsNoTracking()
            .Where(d => d.CourseId != null)
            .GroupBy(d => d.CourseId!.Value)
            .Select(g => new { MaKhoa = g.Key, SoLuong = g.Count() })
            .ToListAsync(ct);
        var hocVien = await _db.Enrollments.AsNoTracking()
            .GroupBy(e => e.CourseId)
            .Select(g => new { MaKhoa = g.Key, SoLuong = g.Count() })
            .ToListAsync(ct);

        var kq = new Dictionary<Guid, CourseCatalogCounts>();
        foreach (var t in taiLieu) kq[t.MaKhoa] = new CourseCatalogCounts(t.SoLuong, 0);
        foreach (var h in hocVien)
            kq[h.MaKhoa] = kq.TryGetValue(h.MaKhoa, out var co) ? co with { Students = h.SoLuong } : new CourseCatalogCounts(0, h.SoLuong);
        return kq;
    }
}
