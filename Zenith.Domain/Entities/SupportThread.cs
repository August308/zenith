using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Một cuộc trò chuyện giữa sinh viên và nhóm Admin.
/// Kind: 0 = Hỗ trợ, 1 = Góp ý. Status: 0 = Mới, 1 = Đang xử lý, 2 = Đã xong.
///
/// Hai cờ chưa đọc tách riêng cho mỗi phía thay vì lưu "lần đọc cuối" từng người: nhóm Admin
/// dùng chung một hộp thư, Admin nào mở cũng tính là "đội hỗ trợ đã xem" — đúng như hộp thư
/// hỗ trợ ngoài đời, và không cần bảng phụ theo từng Admin.
/// </summary>
public class SupportThread : BaseEntity
{
    public Guid UserId { get; set; }
    public int Kind { get; set; }
    public int Status { get; set; }
    public string Subject { get; set; } = string.Empty;
    public DateTime LastMessageAtUtc { get; set; } = DateTime.UtcNow;
    public bool UserUnread { get; set; }
    public bool AdminUnread { get; set; } = true;
}
