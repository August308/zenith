namespace Zenith.Application.Common.DTOs.Dashboard;
public class DashboardDto
{
    public int TotalDocuments { get; set; }
    public int ReadyDocuments { get; set; }
    public int TotalQuizzes { get; set; }
    public int TotalAttempts { get; set; }
    public int FlashcardsDueToday { get; set; }
    public int TotalFlashcards { get; set; }
    public int TotalXp { get; set; }
    public int Level { get; set; }
    public double? LatestQuizScore { get; set; }
    public string? WeaknessRiskLevel { get; set; }      // An toàn / Trung bình / Cao
    public bool HasDailyChallenge { get; set; }
    // 🆕 (2026-08-25) Đích thật cho nút "Daily Challenge": còn quiz đã tạo chưa làm hôm nay thì
    // trỏ tới danh sách quiz, chưa có quiz nào thì trỏ thẳng tới tạo quiz mới.
    public string DailyChallengeUrl { get; set; } = "/quiz";
    // 🆕 XP còn thiếu để lên level tiếp theo — vẽ progress bar trên Dashboard.
    public int XpIntoLevel { get; set; }
    public int XpForNextLevel { get; set; }
    public List<RecentActivityDto> RecentActivities { get; set; } = new();

    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) Bản đồ nhiệt hoạt động + chuỗi ngày liên tiếp.
    ///
    /// Kiểu là chính bản ghi của lớp thuần <c>StudyStreak</c> chứ không phải một DTO sao chép
    /// lại từng trường. Sao chép ở đây chỉ tạo thêm một nơi có thể lệch, mà lớp kia vốn đã
    /// không phụ thuộc gì vào hạ tầng — nó là kết quả tính toán thuần, đúng thứ tầng Ứng dụng
    /// được phép trưng ra.
    ///
    /// Có thể null khi dựng bảng điều khiển thất bại một phần; view phải chịu được điều đó.
    /// </summary>
    public Zenith.Application.Features.Dashboard.StudyStreak.StreakSnapshot? Streak { get; set; }

    // ── 🆕 (2026-09-11, đợt 9) Dashboard Thiên đỉnh ─────────────────────────────────────────
    /// <summary>Bản đồ sao: mỗi chủ đề một ngôi sao — xem SkyMap.</summary>
    public List<Zenith.Application.Features.Dashboard.SkyMap.Star> Stars { get; set; } = new();

    /// <summary>Chủ đề yếu nhất ĐỦ TIN (≥ SkyMap.MinQuestions câu) — việc thứ hai trong "Việc cho hôm nay".</summary>
    public Zenith.Application.Features.Dashboard.SkyMap.Star? WeakestStar { get; set; }

    /// <summary>Lịch học gần nhất người dùng tự đặt (null nếu không có).</summary>
    public NextReminderDto? NextReminder { get; set; }

    /// <summary>🆕 (2026-09-13, đợt 12) Huy hiệu nổi bật — xem Achievements.Highlight.</summary>
    public List<Zenith.Application.Features.Dashboard.Achievements.Badge> Badges { get; set; } = new();

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) "Hôm nay học gì": ba bước đầu tiên cho người mới, hoặc một phiên
    /// ngắn có thứ tự và ước lượng thời gian cho người đang học — xem TodaySession.
    /// </summary>
    public Zenith.Application.Features.Dashboard.TodaySession.Plan? Today { get; set; }
}
public class RecentActivityDto
{
    public string Icon { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
}
/// <summary>🆕 (2026-09-11, đợt 9) Lịch học sắp tới hiện trên Dashboard. Giờ đã đổi sang giờ Việt Nam.</summary>
public class NextReminderDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = "/reminder";
    public DateTime DueLocal { get; set; }
    public bool IsDue { get; set; }
}
