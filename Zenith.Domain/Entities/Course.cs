using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) KHOÁ HỌC do Admin mở. Sinh viên tự ghi danh để đọc tài liệu mẫu,
/// hỏi AI trên tài liệu đó và làm các quiz Admin đã duyệt.
///
/// ━━ VÌ SAO TÀI LIỆU / QUIZ KHÔNG BỊ SAO CHÉP VÀO KHOÁ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tài liệu khoá học vẫn là Document bình thường của Admin (upload, cắt đoạn, nhúng vector qua
/// đúng đường cũ), chỉ gắn thêm <c>Document.CourseId</c>. Sao chép ra bảng riêng thì phải nhân
/// đôi cả đường xử lý PDF → Qdrant; một lỗi sửa ở bên này sẽ quên sửa bên kia.
///
/// ━━ VÌ SAO CreatedByUserId KHÔNG CÓ KHOÁ NGOẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Enrollments đã có đường CASCADE Users → Enrollments. Thêm Users → Courses → Enrollments nữa
/// là SQL Server báo "multiple cascade paths" và migration hỏng. Khoá học cũng không nên biến
/// mất theo tài khoản người mở — Admin khác vẫn quản lý tiếp được.
/// </summary>
public class Course : BaseEntity
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid CreatedByUserId { get; set; }

    /// <summary>False = bản nháp, sinh viên không thấy trong danh mục (Admin vẫn soạn được).</summary>
    public bool IsPublished { get; set; }
}
