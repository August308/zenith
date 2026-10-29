using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) CẢNH BÁO Admin gửi một sinh viên: "làm lại quiz X", "đọc lại
/// chương Y". Sinh viên thấy popup ở lần mở trang kế tiếp và thấy trong chuông thông báo.
///
/// Vì sao lưu ReadAtUtc ở máy chủ thay vì localStorage như các thông báo khác: Admin cần biết
/// sinh viên ĐÃ XEM cảnh báo hay chưa. localStorage chỉ trình duyệt của sinh viên biết.
/// FromUserId không có khoá ngoại — hai đường CASCADE từ Users sẽ làm SQL Server từ chối bảng.
/// </summary>
public class StudentAlert : BaseEntity
{
    public Guid ToUserId { get; set; }
    public Guid FromUserId { get; set; }
    public Guid? CourseId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    /// <summary>Đường dẫn nội bộ "làm lại cái gì" — luôn qua ReminderRules.IsSafeLocalUrl.</summary>
    public string? ActionUrl { get; set; }
    public DateTime? ReadAtUtc { get; set; }
}
