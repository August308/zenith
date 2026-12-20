using Zenith.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zenith.Domain.Interfaces;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

/// <summary>
/// Unit of Work implementation — điều phối tất cả repositories trong 1 DbContext.
/// Lazy initialization: chỉ tạo repository khi cần dùng.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _db;
    private IUserRepository? _users;
    private IDocumentRepository? _documents;
    private IQuizRepository? _quizzes;
    private IChatRepository? _chats;
    private IFlashcardRepository? _flashcards;
    private IActivityLogRepository? _activityLogs;
    private IWeaknessSnapshotRepository? _weaknessSnapshots;
    private IDocumentNoteRepository? _documentNotes;
    private IStudyReminderRepository? _studyReminders;
    private ICourseRepository? _courses;
    private IRepository<Domain.Entities.Question>? _questions;
    private IRepository<Domain.Entities.Enrollment>? _enrollments;
    private IRepository<Domain.Entities.StudentAlert>? _studentAlerts;
    private IRepository<Domain.Entities.SupportThread>? _supportThreads;
    private IRepository<Domain.Entities.SupportMessage>? _supportMessages;
    private IWordPackRepository? _wordPacks;                                   // 🆕 (2026-09-29, đợt 20)
    private IRepository<Domain.Entities.WordShooterRun>? _wordShooterRuns;
    private IRepository<Domain.Entities.EvalQuestion>? _evalQuestions;         // 🆕 (2026-10-07, đợt 23)
    private IRepository<Domain.Entities.EvalRun>? _evalRuns;
    private IRepository<Domain.Entities.QuizStart>? _quizStarts;
    private IRepository<Domain.Entities.BankQuestion>? _bankQuestions;         // 🆕 (2026-10-08, đợt 24)
    private IRepository<Domain.Entities.ExamPaper>? _examPapers;
    private IRepository<Domain.Entities.ExamPaperItem>? _examPaperItems;
    private IRepository<Domain.Entities.ExamSession>? _examSessions;
    private IRepository<Domain.Entities.ExamSubmission>? _examSubmissions;
    private IRepository<Domain.Entities.WeaknessCase>? _weaknessCases;
    private IRepository<Domain.Entities.TokenWallet>? _tokenWallets;               // 🆕 (2026-12-17, đợt 55)
    private IRepository<Domain.Entities.TokenUsageLog>? _tokenUsageLogs;
    private IRepository<Domain.Entities.TokenTopUpOrder>? _tokenTopUpOrders;

    /// <summary>
    /// 🔧 (2026-09-04, đợt 6) Thêm ILoggerFactory.
    ///
    /// DocumentRepository nay có một đường THOÁI LUI ÂM THẦM: nếu không dò được chỉ mục toàn
    /// văn thì nó lùi về cách tìm cũ, chậm hơn nhưng vẫn đúng. Im lặng ở đúng chỗ đó là điều
    /// tệ nhất có thể làm — người bảo trì sẽ thấy tìm kiếm chậm mà không có manh mối nào.
    /// Nên repository đó cần ghi log, và vì các repository ở đây được `new` bằng tay chứ không
    /// qua bộ chứa, logger phải đi qua UnitOfWork.
    ///
    /// Chỉ DocumentRepository nhận logger; các repository còn lại giữ nguyên constructor, vì
    /// chúng không có nhánh thoái lui nào để mà giấu.
    /// </summary>
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm đọc của request — dùng chung cho các repository của UnitOfWork này.
    /// Xem RequestReadCache để biết vì sao và vì sao an toàn.
    /// </summary>
    private readonly RequestReadCache _cache = new();

    public UnitOfWork(AppDbContext db, ILoggerFactory loggerFactory)
    {
        _db = db;
        _loggerFactory = loggerFactory;

        // 🆕 (2026-11-16, đợt 41) Ngay TRƯỚC mỗi lần lưu: xoá mọi mục nhớ phụ thuộc vào bảng sắp đổi. Gắn vào sự kiện của
        // CHÍNH DbContext (chứ không chỉ vào SaveChangesAsync bên dưới) để bắt cả những nơi gọi _db.SaveChangesAsync
        // trực tiếp. Đọc ChangeTracker ở đây là an toàn: SaveChanges vốn tự chạy DetectChanges ngay sau đó.
        _db.SavingChanges += (_, _) => _cache.Invalidate(_db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Metadata.ClrType)
            .ToHashSet());
    }

    public IUserRepository Users => _users ??= new UserRepository(_db, _cache);
    public IDocumentRepository Documents => _documents ??= new DocumentRepository(_db, _loggerFactory.CreateLogger<DocumentRepository>(), _cache);
    public IQuizRepository Quizzes => _quizzes ??= new QuizRepository(_db, _cache);
    public IChatRepository Chats => _chats ??= new ChatRepository(_db);
    public IFlashcardRepository Flashcards => _flashcards ??= new FlashcardRepository(_db, _cache);
    public IActivityLogRepository ActivityLogs => _activityLogs ??= new ActivityLogRepository(_db, _cache);
    public IWeaknessSnapshotRepository WeaknessSnapshots => _weaknessSnapshots ??= new WeaknessSnapshotRepository(_db);
    public IDocumentNoteRepository DocumentNotes => _documentNotes ??= new DocumentNoteRepository(_db);
    public IStudyReminderRepository StudyReminders => _studyReminders ??= new StudyReminderRepository(_db);   // 🆕 (2026-09-11, đợt 9)
    public IRepository<Domain.Entities.Question> Questions => _questions ??= new BaseRepository<Domain.Entities.Question>(_db);
    public ICourseRepository Courses => _courses ??= new CourseRepository(_db);   // 🔧 (đợt 45)
    public IRepository<Domain.Entities.Enrollment> Enrollments => _enrollments ??= new BaseRepository<Domain.Entities.Enrollment>(_db);
    public IRepository<Domain.Entities.StudentAlert> StudentAlerts => _studentAlerts ??= new BaseRepository<Domain.Entities.StudentAlert>(_db);
    public IRepository<Domain.Entities.SupportThread> SupportThreads => _supportThreads ??= new BaseRepository<Domain.Entities.SupportThread>(_db);
    public IRepository<Domain.Entities.SupportMessage> SupportMessages => _supportMessages ??= new BaseRepository<Domain.Entities.SupportMessage>(_db);

    // 🆕 (2026-09-29, đợt 20) Game Bắn Chữ.
    public IWordPackRepository WordPacks => _wordPacks ??= new WordPackRepository(_db);
    // 🔧 (2026-11-11, đợt 39) Bỏ WordPackItems — xem chú thích ở IUnitOfWork (thẻ đi qua WordPack.Items).
    public IRepository<Domain.Entities.WordShooterRun> WordShooterRuns => _wordShooterRuns ??= new BaseRepository<Domain.Entities.WordShooterRun>(_db);

    // 🆕 (2026-10-07, đợt 23) Bộ đánh giá RAG + giờ thi ở máy chủ.
    public IRepository<Domain.Entities.EvalQuestion> EvalQuestions => _evalQuestions ??= new BaseRepository<Domain.Entities.EvalQuestion>(_db);
    public IRepository<Domain.Entities.EvalRun> EvalRuns => _evalRuns ??= new BaseRepository<Domain.Entities.EvalRun>(_db);
    public IRepository<Domain.Entities.QuizStart> QuizStarts => _quizStarts ??= new BaseRepository<Domain.Entities.QuizStart>(_db);

    // 🆕 (2026-10-08, đợt 24) Hệ thống ra đề.
    public IRepository<Domain.Entities.BankQuestion> BankQuestions => _bankQuestions ??= new BaseRepository<Domain.Entities.BankQuestion>(_db);
    public IRepository<Domain.Entities.ExamPaper> ExamPapers => _examPapers ??= new BaseRepository<Domain.Entities.ExamPaper>(_db);
    public IRepository<Domain.Entities.ExamPaperItem> ExamPaperItems => _examPaperItems ??= new BaseRepository<Domain.Entities.ExamPaperItem>(_db);
    public IRepository<Domain.Entities.ExamSession> ExamSessions => _examSessions ??= new BaseRepository<Domain.Entities.ExamSession>(_db);
    public IRepository<Domain.Entities.ExamSubmission> ExamSubmissions => _examSubmissions ??= new BaseRepository<Domain.Entities.ExamSubmission>(_db);

    // 🆕 (2026-10-26, đợt 29) Hồ sơ điểm yếu.
    public IRepository<Domain.Entities.WeaknessCase> WeaknessCases => _weaknessCases ??= new BaseRepository<Domain.Entities.WeaknessCase>(_db);
    public IRepository<Domain.Entities.TokenWallet> TokenWallets => _tokenWallets ??= new BaseRepository<Domain.Entities.TokenWallet>(_db);
    public IRepository<Domain.Entities.TokenUsageLog> TokenUsageLogs => _tokenUsageLogs ??= new BaseRepository<Domain.Entities.TokenUsageLog>(_db);
    public IRepository<Domain.Entities.TokenTopUpOrder> TokenTopUpOrders => _tokenTopUpOrders ??= new BaseRepository<Domain.Entities.TokenTopUpOrder>(_db);

    /// <summary>
    /// 🆕 (2026-09-03) Xem chú thích trong IUnitOfWork — dùng trong khối catch sau khi
    /// SaveChangesAsync ném, và giữa các vòng lặp của job chạy trên nhiều người dùng.
    /// </summary>
    // 🔧 (2026-11-16, đợt 41) Bỏ theo dõi thì bỏ luôn bộ nhớ đọc: các vòng lặp việc nền gọi hàm này sau mỗi người dùng.
    public void ClearTracking() { _db.ChangeTracker.Clear(); _cache.Clear(); }

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
        => await _db.SaveChangesAsync(ct);

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) Dịch va chạm đồng thời thành giá trị trả về — xem IUnitOfWork.
    ///
    /// CHỈ bắt DbUpdateConcurrencyException, không bắt DbUpdateException nói chung: vi phạm
    /// ràng buộc khoá ngoại hay trùng khoá chính là LỖI THẬT của mã gọi, nuốt nó đi thành
    /// "false" sẽ biến một lỗi lập trình thành một vòng thử lại vô nghĩa.
    /// </summary>
    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public async Task BeginTransactionAsync(CancellationToken ct = default)
        => await _db.Database.BeginTransactionAsync(ct);

    public async Task CommitTransactionAsync(CancellationToken ct = default)
        => await _db.Database.CommitTransactionAsync(ct);

    // 🔧 (2026-11-16, đợt 41) Huỷ giao dịch: những gì đã đọc trong giao dịch có thể đã khác cơ sở dữ liệu thật — bỏ hết.
    public async Task RollbackTransactionAsync(CancellationToken ct = default)
    {
        _cache.Clear();
        await _db.Database.RollbackTransactionAsync(ct);
    }

    public void Dispose() => _db.Dispose();
}