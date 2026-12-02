using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

/// <summary>
/// 🆕 (2026-11-25, đợt 45) Kho Course có thêm phép ĐẾM cho trang danh mục khoá học.
///
/// Trước đợt 45, /course (trang mọi sinh viên mở) và /admin/courses tải TOÀN BỘ bảng Enrollments của mọi người dùng
/// và mọi tài liệu thuộc khoá (kèm StudyBriefJson, MindMapJson, AudioOverviewJson — mỗi cột có thể vài chục KB) chỉ để
/// đếm số tài liệu và số học viên mỗi khoá. Chi phí tăng theo tổng số ghi danh của cả hệ thống, và trên Render + Somee
/// mỗi KB kéo về đều đi qua mạng giữa hai nơi. Đếm bằng GROUP BY trong SQL thì mỗi khoá trả về đúng một dòng.
/// </summary>
public interface ICourseRepository : IRepository<Course>
{
    /// <summary>Số tài liệu và số học viên của MỌI khoá có ít nhất một trong hai. Khoá vắng mặt ⇒ cả hai bằng 0.</summary>
    Task<IReadOnlyDictionary<Guid, CourseCatalogCounts>> GetCatalogCountsAsync(CancellationToken ct = default);
}

/// <summary>Số liệu của một khoá trên trang danh mục.</summary>
public sealed record CourseCatalogCounts(int Documents, int Students);
