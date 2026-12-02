using Zenith.Application.Common;
using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class QuizRepository : BaseRepository<Quiz>, IQuizRepository
{
    // 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm đọc của request — xem RequestReadCache. null = không nhớ (vd. dựng tay trong test).
    private readonly RequestReadCache? _cache;
    private static readonly Type[] PhuThuocQuiz = { typeof(Quiz) };
    private static readonly Type[] PhuThuocLuotLam = { typeof(QuizAttempt), typeof(Quiz), typeof(Question) };

    public QuizRepository(AppDbContext db, RequestReadCache? cache = null) : base(db) { _cache = cache; }
    // 🔧 (2026-09-03) AsNoTracking: đã kiểm cả năm nơi gọi (GetQuizDetailQuery,
    // SubmitQuizCommand, GenerateDailyChallengeCommand, CreateRetryQuizCommand) — không nơi
    // nào SỬA quiz hay câu hỏi lấy về; hai lệnh tạo bài mới chỉ ĐỌC để sao chép nội dung
    // sang thực thể Question mới. Bỏ theo dõi thay đổi cho một quiz 30 câu ở mỗi lượt xem
    // và mỗi lượt nộp bài là tiết kiệm thật, không đánh đổi gì.
    public async Task<Quiz?> GetWithQuestionsAsync(Guid quizId, CancellationToken ct = default)
        => await _set.AsNoTracking().Include(q => q.Questions).FirstOrDefaultAsync(q => q.Id == quizId, ct);
    // 🔧 (2026-11-16, đợt 41) Nhớ trong request: Hồ sơ, Nhắc lịch, Tìm kiếm… gọi hàm này hai lần mỗi trang.
    public Task<IReadOnlyList<Quiz>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
        => Nho("quiz-cua:" + userId.ToString("N"), PhuThuocQuiz,
            async () => (IReadOnlyList<Quiz>)await _set.Where(q => q.UserId == userId && q.IsActive).OrderByDescending(q => q.CreatedAt).ToListAsync(ct));
    public async Task<IReadOnlyList<QuizAttempt>> GetAttemptsAsync(Guid userId, Guid quizId, CancellationToken ct = default)
        => await _db.QuizAttempts.Where(a => a.UserId == userId && a.QuizId == quizId).OrderByDescending(a => a.CompletedAt).ToListAsync(ct);
    public async Task<IReadOnlyDictionary<Guid, QuizAttemptSummary>> GetAttemptSummariesAsync(Guid userId, CancellationToken ct = default)
        // Gom nhóm ngay trên SQL: chỉ trả về một dòng (mã quiz, số lượt, điểm gần nhất) cho mỗi quiz — không kéo
        // AnswersJson. "Điểm gần nhất" = điểm của lượt có CompletedAt lớn nhất, đúng thứ tự GetAttemptsAsync dùng.
        => (await _db.QuizAttempts.AsNoTracking()
                .Where(a => a.UserId == userId)
                .GroupBy(a => a.QuizId)
                .Select(g => new
                {
                    QuizId = g.Key,
                    Count = g.Count(),
                    LastScore = g.OrderByDescending(a => a.CompletedAt).Select(a => (int?)a.Score).FirstOrDefault()
                })
                .ToListAsync(ct))
            .ToDictionary(x => x.QuizId, x => new QuizAttemptSummary(x.QuizId, x.Count, x.LastScore));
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
    ///
    /// 🔧 (2026-11-16, đợt 41) Nhớ trong request (RequestReadCache). Trang Điểm yếu gọi hàm này ba lần — báo cáo, kế
    /// hoạch ôn, hồ sơ 6 yếu tố — mỗi lần HAI câu SQL vì AsSplitQuery: sáu vòng mạng tới Somee cho cùng một dữ liệu.
    /// Kết quả là AsNoTracking và không nơi gọi nào sửa nó (đã rà 22 nơi gọi), nên dùng chung một bản là an toàn.
    /// </summary>
    public Task<IReadOnlyList<QuizAttempt>> GetAllAttemptsByUserAsync(Guid userId, CancellationToken ct = default)
        => Nho("luot-lam-cua:" + userId.ToString("N"), PhuThuocLuotLam,
            async () => (IReadOnlyList<QuizAttempt>)await _db.QuizAttempts
                .AsNoTracking()
                .AsSplitQuery()
                .Include(a => a.Quiz).ThenInclude(q => q.Questions)
                .Where(a => a.UserId == userId)
                .OrderByDescending(a => a.CompletedAt)
                .ToListAsync(ct));

    private Task<T> Nho<T>(string khoa, Type[] phuThuoc, Func<Task<T>> nap)
        => _cache is null ? nap() : _cache.GetOrLoadAsync(khoa, phuThuoc, nap);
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
    //
    // 🔧 (2026-11-25, đợt 45) CHỈ LƯỢT ĐẦU của mỗi bài, và BỎ bài "Làm lại câu sai".
    // Bản cũ gộp MỌI lượt: nộp lại một bài đã xem đáp án mười lần là kéo điểm trung bình về gần 100 và số "bài đã làm"
    // tăng mười — XP đã chặn nộp lại từ đợt 11 nhưng bảng xếp hạng thì chưa. NOT EXISTS "có lượt sớm hơn trên cùng bài"
    // chạy trên chỉ mục (UserId, QuizId, CompletedAt) có sẵn của QuizAttempts. Hai lượt trùng đúng từng tick đồng hồ thì
    // cả hai được tính — chấp nhận, vì nộp trùng đã bị gộp ở SubmitQuizCommandHandler (CuaSoNopTrung).
    // Lọc kỳ (since) áp lên CHÍNH lượt đầu: làm lại trong tuần này một bài đã làm từ tuần trước không đưa ai lên bảng tuần.
    public async Task<IReadOnlyList<LeaderboardRow>> GetLeaderboardRowsAsync(DateTime? since, CancellationToken ct = default)
        => await _db.QuizAttempts.AsNoTracking()
            .Where(a => a.Quiz.RetryOfAttemptId == null)
            .Where(a => !_db.QuizAttempts.Any(b => b.UserId == a.UserId && b.QuizId == a.QuizId && b.CompletedAt < a.CompletedAt))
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
