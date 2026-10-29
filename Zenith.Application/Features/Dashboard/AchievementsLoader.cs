using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Dashboard;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) Gom số liệu cho <see cref="Achievements"/> từ cơ sở dữ liệu.
///
/// Tách khỏi Achievements (hàm thuần, có test) theo đúng quy ước của dự án: phần TÍNH nằm ở
/// lớp thuần, phần ĐỌC DỮ LIỆU nằm ở đây. Hai nơi gọi — Bảng điều khiển và Hồ sơ — dùng chung
/// hàm này; nếu mỗi nơi tự gom thì hai trang sẽ hiện hai bộ huy hiệu khác nhau cho cùng một
/// người, kiểu sai mà người dùng phát hiện trước lập trình viên.
/// </summary>
public static class AchievementsLoader
{
    /// <summary>Bản tự đi hỏi mọi thứ — dùng ở trang Hồ sơ, nơi chưa có sẵn dữ liệu nào.</summary>
    public static async Task<Achievements.Stats> LoadAsync(IUnitOfWork uow, Guid userId, CancellationToken ct = default)
    {
        var docs = await uow.Documents.GetByUserIdAsync(userId, ct);
        var quizzes = await uow.Quizzes.GetByUserIdAsync(userId, ct);
        var attempts = await uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        var cards = await uow.Flashcards.GetByUserIdAsync(userId, ct: ct);
        var user = await uow.Users.GetByIdAsync(userId, ct);
        var theoNgay = await uow.ActivityLogs.GetDailyActivityAsync(userId, DateTime.MinValue, StudyStreak.StudyActionPrefixes, ct);
        var streak = StudyStreak.Build(theoNgay.Select(t => new StudyStreak.DailyCount(t.DateVn, t.Count)).ToList(), Common.VietnamTime.Now.Date);

        return await FromAsync(uow, userId, docs.Count, quizzes.Count, attempts, cards.Count, user?.XpPoints ?? 0, streak, ct);
    }

    /// <summary>
    /// Bản DÙNG LẠI dữ liệu đã nạp — dành cho Bảng điều khiển, nơi tài liệu, quiz, lượt làm bài,
    /// thẻ và chuỗi ngày đều vừa được truy vấn xong. Gọi bản trên ở đó là chạy lại nguyên bộ
    /// truy vấn lần thứ hai, ngay trên trang đầu tiên sau khi đăng nhập.
    /// </summary>
    public static async Task<Achievements.Stats> FromAsync(
        IUnitOfWork uow, Guid userId,
        int soTaiLieu, int soQuiz, IReadOnlyList<Domain.Entities.QuizAttempt> attempts, int soThe, int xp,
        StudyStreak.StreakSnapshot streak, CancellationToken ct = default)
    {

        // "Trọn vẹn" đếm theo SỐ BÀI đạt 100, không theo số lượt: làm lại một bài dễ mười lần
        // không phải là mười thành tích. Cùng lý do MonitorRules.AverageBestScore lấy điểm cao
        // nhất mỗi người thay vì trung bình mọi lượt.
        var soBaiTronVen = attempts.Where(a => a.Score >= 100).Select(a => a.QuizId).Distinct().Count();

        var ghiDanh = await uow.Enrollments.FindAsync(e => e.UserId == userId, ct);
        var maKhoa = ghiDanh.Select(e => e.CourseId).Distinct().ToList();

        // MỘT truy vấn cho mọi khoá, rồi nhóm trong bộ nhớ. Bản đầu hỏi cơ sở dữ liệu một lần
        // cho MỖI khoá đã ghi danh — kiểu N+1 kinh điển, và nó nằm ngay trên Bảng điều khiển,
        // trang đầu tiên sau khi đăng nhập.
        var quizTheoKhoa = maKhoa.Count == 0
            ? new List<Domain.Entities.Quiz>()
            : (await uow.Quizzes.FindAsync(q => q.CourseId != null && maKhoa.Contains(q.CourseId.Value) && q.IsActive && q.IsPublished, ct)).ToList();

        var daLam = attempts.Select(a => a.QuizId).ToHashSet();
        var soKhoaXong = maKhoa.Count(k =>
        {
            var cua = quizTheoKhoa.Where(q => q.CourseId == k).Select(q => q.Id).ToList();
            // Khoá chưa có quiz nào thì KHÔNG tính là đã hoàn thành — cùng lý do
            // CourseRules.ProgressPercent trả 0 cho khoá rỗng: khen một việc chưa tồn tại.
            return cua.Count > 0 && cua.All(daLam.Contains);
        });

        return new Achievements.Stats(
            Documents: soTaiLieu,
            Quizzes: soQuiz,
            Attempts: attempts.Count,
            Flashcards: soThe,
            CurrentStreak: streak.CurrentStreak,
            LongestStreak: streak.LongestStreak,
            ActiveDays: streak.ActiveDays,
            Xp: xp,
            BestScore: attempts.Count == 0 ? 0 : attempts.Max(a => a.Score),
            PerfectScores: soBaiTronVen,
            CoursesEnrolled: ghiDanh.Count,
            CoursesCompleted: soKhoaXong);
    }
}
