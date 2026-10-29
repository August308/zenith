using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class QuizRepository : BaseRepository<Quiz>, IQuizRepository
{
    public QuizRepository(AppDbContext db) : base(db) { }
    // 🔧 (2026-09-03) AsNoTracking: đã kiểm cả năm nơi gọi (GetQuizDetailQuery,
    // SubmitQuizCommand, GenerateDailyChallengeCommand, CreateRetryQuizCommand) — không nơi
    // nào SỬA quiz hay câu hỏi lấy về; hai lệnh tạo bài mới chỉ ĐỌC để sao chép nội dung
    // sang thực thể Question mới. Bỏ theo dõi thay đổi cho một quiz 30 câu ở mỗi lượt xem
    // và mỗi lượt nộp bài là tiết kiệm thật, không đánh đổi gì.
    public async Task<Quiz?> GetWithQuestionsAsync(Guid quizId, CancellationToken ct = default)
        => await _set.AsNoTracking().Include(q => q.Questions).FirstOrDefaultAsync(q => q.Id == quizId, ct);
    public async Task<IReadOnlyList<Quiz>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
        => await _set.Where(q => q.UserId == userId && q.IsActive).OrderByDescending(q => q.CreatedAt).ToListAsync(ct);
    public async Task<IReadOnlyList<QuizAttempt>> GetAttemptsAsync(Guid userId, Guid quizId, CancellationToken ct = default)
        => await _db.QuizAttempts.Where(a => a.UserId == userId && a.QuizId == quizId).OrderByDescending(a => a.CompletedAt).ToListAsync(ct);
    /// <summary>
    /// 🔧 (2026-09-03) Thêm AsNoTracking + AsSplitQuery. Đây là truy vấn nặng nhất của dự án:
    /// nó chạy cho MỌI người dùng trong WeaknessSnapshotJob, và ba vấn đề cộng dồn lên nhau.
    ///
    /// • AsSplitQuery — chống NỔ TÍCH DESCARTES. Include(Quiz).ThenInclude(Questions) trong
    ///   một câu SQL duy nhất tạo tích Attempt × Question: một người có 40 lượt làm trên các
    ///   quiz 20 câu là 800 dòng, và MỖI dòng lặp lại toàn bộ cột của Attempt lẫn Quiz. Tách
    ///   thành nhiều câu truy vấn thì mỗi bảng chỉ truyền đúng số dòng thật của nó.
    ///
    /// • AsNoTracking — dữ liệu này chỉ để ĐỌC và tổng hợp (BuildReport, PickQuestions), không
    ///   nơi nào sửa. Bật theo dõi thay đổi bắt EF chụp ảnh trạng thái từng thực thể; trong
    ///   job chạy vòng lặp qua hàng trăm người dùng trên CÙNG một DbContext, ChangeTracker
    ///   phình lên không giới hạn và DetectChanges là O(n²) — job chậm dần rồi treo. Nguy hiểm
    ///   hơn nữa: SaveChanges cuối job sẽ ghi lại mọi thực thể đã bị sửa vô ý của mọi người.
    ///
    /// Bên gọi trong vòng lặp dài vẫn nên gọi thêm IUnitOfWork.ClearTracking() sau mỗi vòng.
    /// </summary>
    public async Task<IReadOnlyList<QuizAttempt>> GetAllAttemptsByUserAsync(Guid userId, CancellationToken ct = default)
        => await _db.QuizAttempts
            .AsNoTracking()
            .AsSplitQuery()
            .Include(a => a.Quiz).ThenInclude(q => q.Questions)
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.CompletedAt)
            .ToListAsync(ct);
    // 🆕 (2026-09-12, đợt 10) Contains trên danh sách Id dịch thành IN (...) — danh sách quiz
    // của một khoá chỉ vài chục phần tử, không chạm giới hạn 2100 tham số của SQL Server.
    public async Task<IReadOnlyList<QuizAttempt>> GetAttemptsByUserForQuizzesAsync(Guid userId, IReadOnlyCollection<Guid> quizIds, CancellationToken ct = default)
        => await _db.QuizAttempts.AsNoTracking().Where(a => a.UserId == userId && quizIds.Contains(a.QuizId)).ToListAsync(ct);
    public async Task<IReadOnlyList<QuizAttempt>> GetAttemptsForQuizzesAsync(IReadOnlyCollection<Guid> quizIds, CancellationToken ct = default)
        => await _db.QuizAttempts.AsNoTracking().AsSplitQuery()
            .Include(a => a.Quiz).ThenInclude(q => q.Questions)
            .Where(a => quizIds.Contains(a.QuizId))
            .OrderByDescending(a => a.CompletedAt)
            .ToListAsync(ct);
    public async Task<int> CountAttemptsAsync(Guid quizId, CancellationToken ct = default)
        => await _db.QuizAttempts.CountAsync(a => a.QuizId == quizId, ct);
    public async Task<QuizAttempt> AddAttemptAsync(QuizAttempt attempt, CancellationToken ct = default)
    {
        await _db.QuizAttempts.AddAsync(attempt, ct);
        return attempt;
    }
    // 🔧 (2026-09-03) AsNoTracking — chỉ phục vụ trang Kết quả và hai lệnh tạo bài mới từ
    // câu sai; không nơi nào sửa lượt làm bài đã lưu.
    public async Task<QuizAttempt?> GetAttemptByIdAsync(Guid attemptId, CancellationToken ct = default)
        => await _db.QuizAttempts.AsNoTracking().Include(a => a.Quiz).ThenInclude(q => q.Questions)
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);

    // 🆕 (2026-09-19) Phép gộp chạy DƯỚI cơ sở dữ liệu — xem chú thích ở IQuizRepository.
    // Average(a => (double)a.Score): ép kiểu ngay trong biểu thức để SQL Server chia số thực,
    // không thì AVG trên cột int cắt cụt phần thập phân và điểm trung bình luôn bị làm tròn xuống.
    public async Task<IReadOnlyList<LeaderboardRow>> GetLeaderboardRowsAsync(DateTime? since, CancellationToken ct = default)
        => await _db.QuizAttempts.AsNoTracking()
            .Where(a => since == null || a.CompletedAt >= since)
            .GroupBy(a => a.UserId)
            .Select(g => new LeaderboardRow(
                g.Key,
                g.Count(),
                g.Average(a => (double)a.Score),
                g.Max(a => a.Score)))
            .ToListAsync(ct);

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Dữ liệu thô cho ItemCalibrationJob.
    ///
    /// AsSplitQuery là BẮT BUỘC ở đây chứ không phải tối ưu tuỳ chọn: đây là truy vấn duy nhất
    /// trong dự án gộp Include hai cấp trên phạm vi TOÀN HỆ THỐNG (mọi người dùng). Trong một
    /// câu SQL duy nhất, tích Attempt × Question sẽ nhân số dòng lên hàng trăm nghìn và mỗi
    /// dòng lặp lại toàn bộ cột của Attempt lẫn Quiz — đủ để làm nghẽn cả máy chủ cơ sở dữ liệu.
    /// </summary>
    public async Task<IReadOnlyList<QuizAttempt>> GetAttemptsForCalibrationAsync(
        DateTime? since, CancellationToken ct = default)
        => await _db.QuizAttempts
            .AsNoTracking()
            .AsSplitQuery()
            .Include(a => a.Quiz).ThenInclude(q => q.Questions)
            .Where(a => (since == null || a.CompletedAt >= since) && !a.Quiz.IsAdaptive)
            .ToListAsync(ct);
}
