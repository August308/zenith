namespace Zenith.Application.Common.DTOs.Chat;
public class ChatSessionDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public Guid? DocumentId { get; set; }
    public string? DocumentTitle { get; set; }
    public int TotalMessages { get; set; }
    public DateTime? LastActiveAt { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Phiên này đang ở CHẾ ĐỘ SOCRATIC (AI hỏi ngược dẫn dắt thay vì
    /// đưa đáp án ngay). Chốt ở mức phiên — xem chú thích trong ChatSession.IsSocratic.
    /// </summary>
    public bool IsSocratic { get; set; }

    /// <summary>🆕 (2026-10-07, đợt 23) Khác null ⇒ phiên hỏi trên cả một khoá học.</summary>
    public Guid? CourseId { get; set; }
    public string? CourseTitle { get; set; }
}
