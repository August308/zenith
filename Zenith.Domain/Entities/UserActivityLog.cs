using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// Log hoạt động của user — dùng cho WeaknessEngine và BestHourDetection.
/// ♻️ EduRAG: Giữ nguyên schema UserActivityLog.
/// 🆕 Zenith: Thêm Metadata JSON cho extra data.
/// Action examples: "RagChat:{docId}", "SubmitQuiz:{quizId}", "ReviewFlashcard", "UploadDoc"
/// WeaknessEngine dùng: đếm activity/tuần (IsBursting, ForgottenKnowledge, BestHour).
/// </summary>
public class UserActivityLog : BaseEntity
{
    public Guid UserId { get; set; }
    public string Action { get; set; } = string.Empty;              // ♻️ EduRAG pattern
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string? MetadataJson { get; set; }                       // 🆕 JSON extra context

    // Navigation
    public User User { get; set; } = null!;
}
