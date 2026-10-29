namespace Zenith.Domain.Common;

/// <summary>
/// 🆕 (2026-08-25) FIX BUG: <c>User.XpPoints</c> được cộng dồn mỗi lần nộp quiz
/// (SubmitQuizCommand) nhưng <c>User.Level</c> chưa từng được TÍNH LẠI ở bất kỳ đâu — vẫn giữ
/// nguyên giá trị 1 gán lúc đăng ký (RegisterCommand) mãi mãi. Sidebar/Dashboard vẫn hiện đúng
/// XP tăng dần nhưng Level đứng yên ở "Lv.1" dù học bao nhiêu đi nữa.
/// Công thức đơn giản, dễ hiểu: cứ 100 XP lên 1 level (Lv.1 = 0–99 XP, Lv.2 = 100–199 XP, ...).
/// Đặt ở Domain layer (thuần tính toán, không phụ thuộc gì) để dùng lại được ở cả nơi CỘNG XP
/// (SubmitQuizCommand — ghi Level mới vào DB) lẫn nơi HIỂN THỊ (ZenithControllerBase,
/// GetDashboardQueryHandler — tính lại từ XpPoints mỗi lần đọc, tự "chữa" luôn các user đã có
/// Level sai từ trước khi fix này tồn tại, không cần migration/backfill DB).
/// </summary>
public static class LevelCalculator
{
    private const int XpPerLevel = 100;

    public static int CalculateLevel(int xpPoints)
        => 1 + Math.Max(0, xpPoints) / XpPerLevel;

    /// <summary>XP còn thiếu để lên level tiếp theo — dùng cho thanh tiến trình trên Dashboard.</summary>
    public static int XpIntoCurrentLevel(int xpPoints)
        => Math.Max(0, xpPoints) % XpPerLevel;

    public static int XpNeededForNextLevel() => XpPerLevel;
}
