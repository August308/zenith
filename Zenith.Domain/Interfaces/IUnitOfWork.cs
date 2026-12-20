using Zenith.Domain.Interfaces.Repositories;

namespace Zenith.Domain.Interfaces;

/// <summary>
/// Unit of Work — điều phối tất cả repositories trong 1 transaction.
/// Application layer dùng IUnitOfWork thay vì inject từng repository riêng lẻ.
/// </summary>
public interface IUnitOfWork : IDisposable
{
    IUserRepository Users { get; }
    IDocumentRepository Documents { get; }
    IQuizRepository Quizzes { get; }
    IChatRepository Chats { get; }
    IFlashcardRepository Flashcards { get; }
    IActivityLogRepository ActivityLogs { get; }
    IWeaknessSnapshotRepository WeaknessSnapshots { get; }

    /// <summary>🆕 (2026-09-03, đợt 5) Ghi chú người học gắn vào từng đoạn tài liệu.</summary>
    IDocumentNoteRepository DocumentNotes { get; }

    /// <summary>🆕 (2026-09-11, đợt 9) Lịch học người dùng tự đặt.</summary>
    IStudyReminderRepository StudyReminders { get; }

    // 🆕 (2026-09-12, đợt 10) Khoá học, cảnh báo, hỗ trợ. Dùng thẳng IRepository<T> chung —
    // chưa có truy vấn riêng nào đáng một interface riêng; khi cần thì tách ra như StudyReminders.
    ICourseRepository Courses { get; }   // 🔧 (2026-11-25, đợt 45) thêm phép đếm cho trang danh mục
    /// <summary>Sửa/xoá TỪNG câu hỏi khi Admin duyệt quiz khoá học (IQuizRepository chỉ nạp cả bài, không theo dõi).</summary>
    IRepository<Entities.Question> Questions { get; }
    IRepository<Entities.Enrollment> Enrollments { get; }
    IRepository<Entities.StudentAlert> StudentAlerts { get; }
    IRepository<Entities.SupportThread> SupportThreads { get; }
    IRepository<Entities.SupportMessage> SupportMessages { get; }

    /// <summary>
    /// 🆕 (2026-09-29, đợt 20) Game Bắn Chữ. WordPacks cần interface riêng vì phải nạp kèm thẻ
    /// con (Include), còn WordShooterRuns dùng IRepository&lt;T&gt; chung — chưa có truy vấn nào
    /// đáng một interface riêng.
    /// </summary>
    IWordPackRepository WordPacks { get; }
    // 🔧 (2026-11-11, đợt 39) Bỏ WordPackItems: thẻ của bộ từ luôn được thêm/đọc qua WordPack.Items (Include trong
    // WordPackRepository), không chỗ nào gọi kho riêng của bảng này. Bảng WordPackItems trong CSDL giữ nguyên.
    IRepository<Entities.WordShooterRun> WordShooterRuns { get; }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Bộ đánh giá RAG (câu hỏi + lượt chạy) và dấu mốc bắt đầu làm bài.
    /// Cả ba dùng IRepository&lt;T&gt; chung — chỉ có tra theo khoá và lọc theo một cột.
    /// </summary>
    IRepository<Entities.EvalQuestion> EvalQuestions { get; }
    IRepository<Entities.EvalRun> EvalRuns { get; }
    IRepository<Entities.QuizStart> QuizStarts { get; }

    // 🆕 (2026-10-08, đợt 24) Hệ thống ra đề: ngân hàng câu hỏi → đề gốc (kèm bản chụp câu hỏi) → ca thi → bài làm.
    IRepository<Entities.BankQuestion> BankQuestions { get; }
    IRepository<Entities.ExamPaper> ExamPapers { get; }
    IRepository<Entities.ExamPaperItem> ExamPaperItems { get; }
    IRepository<Entities.ExamSession> ExamSessions { get; }
    IRepository<Entities.ExamSubmission> ExamSubmissions { get; }

    // 🆕 (2026-10-26, đợt 29) Hồ sơ điểm yếu — vòng chữa.
    IRepository<Entities.WeaknessCase> WeaknessCases { get; }

    // 🆕 (2026-12-17, đợt 55) Ví token: ví (Id = mã người dùng), nhật ký từng lượt tính token, đơn nạp.
    IRepository<Entities.TokenWallet> TokenWallets { get; }
    IRepository<Entities.TokenUsageLog> TokenUsageLogs { get; }
    IRepository<Entities.TokenTopUpOrder> TokenTopUpOrders { get; }

    /// <summary>
    /// 🆕 (2026-09-03) Bỏ hết thay đổi đang chờ và ngừng theo dõi mọi thực thể.
    ///
    /// Cần cho đúng MỘT tình huống, nhưng là tình huống bắt buộc: khi SaveChangesAsync ném,
    /// các thực thể vừa thêm VẪN ở trạng thái Added. Lần SaveChangesAsync tiếp theo — kể cả
    /// lần chỉ định ghi một cột trạng thái lỗi — sẽ thử chèn lại đúng những dòng vừa gây lỗi
    /// và ném lần nữa. Phải dọn sạch trước khi ghi bất cứ thứ gì trong khối catch.
    ///
    /// Cũng hữu ích cho job chạy vòng lặp dài trên nhiều người dùng: dọn sau mỗi vòng để
    /// ChangeTracker không phình ra (DetectChanges là O(n²) theo số thực thể được theo dõi).
    /// </summary>
    void ClearTracking();

    /// <summary>Lưu tất cả thay đổi trong transaction hiện tại.</summary>
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) Lưu, nhưng VA CHẠM ĐỒNG THỜI trả về false thay vì ném.
    ///
    /// ━━ VÌ SAO CẦN MỘT PHƯƠNG THỨC RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Tầng Ứng dụng KHÔNG tham chiếu EF Core (xem Zenith.Application.csproj — cố ý như vậy
    /// để luật nghiệp vụ không dính vào một công nghệ truy cập dữ liệu cụ thể), nên nó không
    /// thể viết `catch (DbUpdateConcurrencyException)`. Nếu muốn xử lý va chạm ở tầng đó thì
    /// hoặc kéo EF vào Ứng dụng — phá kiến trúc — hoặc dịch ngoại lệ thành một giá trị trả về
    /// ngay tại ranh giới. Đây là cách thứ hai.
    ///
    /// Trả về false nghĩa là: KHÔNG có gì được ghi, dòng dữ liệu đã bị người khác đổi kể từ
    /// lúc mình đọc. Nơi gọi nên ClearTracking, đọc lại, tính lại rồi thử lần nữa.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);

    /// <summary>Bắt đầu transaction — dùng cho các operation phức tạp nhiều bước.</summary>
    Task BeginTransactionAsync(CancellationToken ct = default);

    /// <summary>Commit transaction.</summary>
    Task CommitTransactionAsync(CancellationToken ct = default);

    /// <summary>Rollback transaction khi có lỗi.</summary>
    Task RollbackTransactionAsync(CancellationToken ct = default);
}
