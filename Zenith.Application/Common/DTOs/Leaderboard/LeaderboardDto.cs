namespace Zenith.Application.Common.DTOs.Leaderboard;

/// <summary>
/// 🆕 (2026-08-25) Bảng xếp hạng — ♻️ ý tưởng từ LeaderboardController của project cũ EduRAG
/// (rank theo điểm quiz trung bình, có filter theo kỳ, có card "hạng của tôi" nổi bật), viết lại
/// hoàn toàn cho khớp kiến trúc Zenith (Command/Query handler, không có RoleId/khoá học).
/// </summary>
public class LeaderboardDto
{
    public string Period { get; set; } = "all";                  // "all" | "week" | "month"
    public List<LeaderboardEntryDto> TopEntries { get; set; } = new(); // Top 50, đã xếp hạng
    public LeaderboardEntryDto? MyEntry { get; set; }             // Hạng của user hiện tại (kể cả khi ngoài top 50)
    public int TotalRankedUsers { get; set; }                     // Tổng số user có ít nhất 1 lần làm quiz trong kỳ
}

public class LeaderboardEntryDto
{
    public Guid UserId { get; set; }
    public int Rank { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public int AttemptCount { get; set; }
    public double AverageScore { get; set; }
    public int BestScore { get; set; }
    public int XpPoints { get; set; }
    public int Level { get; set; }
    public bool IsCurrentUser { get; set; }
}
