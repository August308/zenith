using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data;

/// <summary>
/// EF Core DbContext chính của Zenith.
/// ♻️ EduRAG: Pattern từ EduRagContext — đổi tên entities, thêm entities mới.
/// Index quan trọng được định nghĩa trong OnModelCreating.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // ♻️ EduRAG entities (đổi tên/schema)
    public DbSet<User> Users { get; set; }
    public DbSet<Document> Documents { get; set; }
    public DbSet<DocumentChunk> DocumentChunks { get; set; }
    public DbSet<ChatSession> ChatSessions { get; set; }
    public DbSet<ChatMessage> ChatMessages { get; set; }
    public DbSet<UserActivityLog> UserActivityLogs { get; set; }
    public DbSet<WeaknessSnapshot> WeaknessSnapshots { get; set; }

    // 🆕 Zenith entities
    public DbSet<Quiz> Quizzes { get; set; }
    public DbSet<Question> Questions { get; set; }
    public DbSet<QuizAttempt> QuizAttempts { get; set; }
    public DbSet<Flashcard> Flashcards { get; set; }

    // 🆕 (2026-09-03, đợt 5) Ghi chú người học gắn vào từng đoạn tài liệu.
    public DbSet<DocumentNote> DocumentNotes { get; set; }

    // 🆕 (2026-09-11, đợt 9) Lịch học người dùng tự đặt cho từng bài.
    public DbSet<StudyReminder> StudyReminders { get; set; }

    // 🆕 (2026-09-12, đợt 10) Khoá học, cảnh báo của Admin, hộp thư hỗ trợ.
    public DbSet<Course> Courses { get; set; }
    public DbSet<Enrollment> Enrollments { get; set; }
    public DbSet<StudentAlert> StudentAlerts { get; set; }
    public DbSet<SupportThread> SupportThreads { get; set; }
    public DbSet<SupportMessage> SupportMessages { get; set; }

    // 🆕 (2026-09-29, đợt 20) Game Bắn Chữ: bộ thẻ, thẻ trong bộ, ván chơi đã kết thúc.
    public DbSet<WordPack> WordPacks { get; set; }
    public DbSet<WordPackItem> WordPackItems { get; set; }
    public DbSet<WordShooterRun> WordShooterRuns { get; set; }

    // 🆕 (2026-10-07, đợt 23) Bộ đánh giá RAG + dấu mốc bắt đầu làm bài (giờ thi ở máy chủ).
    public DbSet<EvalQuestion> EvalQuestions { get; set; }
    public DbSet<EvalRun> EvalRuns { get; set; }
    public DbSet<QuizStart> QuizStarts { get; set; }

    // 🆕 (2026-10-08, đợt 24) Hệ thống ra đề.
    public DbSet<BankQuestion> BankQuestions { get; set; }
    public DbSet<ExamPaper> ExamPapers { get; set; }
    public DbSet<ExamPaperItem> ExamPaperItems { get; set; }
    public DbSet<ExamSession> ExamSessions { get; set; }
    public DbSet<ExamSubmission> ExamSubmissions { get; set; }

    // 🆕 (2026-10-26, đợt 29) Hồ sơ điểm yếu — vòng chữa.
    public DbSet<WeaknessCase> WeaknessCases { get; set; }

    // 🆕 (2026-12-17, đợt 55) Ví token + nhật ký tính token + đơn nạp (VNPay / mô phỏng / Admin tặng).
    public DbSet<TokenWallet> TokenWallets { get; set; }
    public DbSet<TokenUsageLog> TokenUsageLogs { get; set; }
    public DbSet<TokenTopUpOrder> TokenTopUpOrders { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Apply tất cả configurations từ thư mục Configurations/
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }

    /// <summary>Override SaveChangesAsync để auto-update UpdatedAt.</summary>
    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // Auto-update UpdatedAt cho tất cả Modified entities ♻️ EduRAG pattern
        var entries = ChangeTracker.Entries<Zenith.Domain.Common.BaseEntity>()
            .Where(e => e.State == EntityState.Modified);
        foreach (var entry in entries)
            entry.Entity.UpdatedAt = DateTime.UtcNow;
        return await base.SaveChangesAsync(ct);
    }
}