using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Sinh viên ghi danh vào một khoá. Chỉ mục duy nhất (CourseId, UserId)
/// chặn ghi danh trùng khi người dùng bấm hai lần liên tiếp — kiểm "đã có chưa" ở controller
/// không đủ vì hai request có thể cùng qua bước kiểm trước khi một cái kịp lưu.
/// </summary>
public class Enrollment : BaseEntity
{
    public Guid CourseId { get; set; }
    public Guid UserId { get; set; }
}
