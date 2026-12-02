using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

public interface IQuizRepository : IRepository<Quiz>
{
    Task<Quiz?> GetWithQuestionsAsync(Guid quizId, CancellationToken ct = default);
    Task<IReadOnlyList<Quiz>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<QuizAttempt>> GetAttemptsAsync(Guid userId, Guid quizId, CancellationToken ct = default);
    /// <summary>
    /// 🆕 (2026-11-23, đợt 43) Số lượt làm + điểm lượt gần nhất của MỖI quiz của một người — MỘT truy vấn.
    /// Trang /quiz trước đây gọi GetAttemptsAsync cho từng quiz (N+1): thêm một quiz là thêm một lượt khứ hồi
    /// (~0,2 s tới Somee), và mỗi lượt còn kéo nguyên dòng QuizAttempt kèm AnswersJson chỉ để đếm.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, QuizAttemptSummary>> GetAttemptSummariesAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<QuizAttempt>> GetAllAttemptsByUserAsync(Guid userId, CancellationToken ct = default);
    /// <summary>🆕 (2026-09-12, đợt 10) Lượt làm của MỘT người trên một nhóm quiz (trang khoá học).</summary>
    Task<IReadOnlyList<QuizAttempt>> GetAttemptsByUserForQuizzesAsync(Guid userId, IReadOnlyCollection<Guid> quizIds, CancellationToken ct = default);
    /// <summary>🆕 (2026-09-12, đợt 10) Mọi lượt làm trên một nhóm quiz, kèm câu hỏi — bảng giám sát của Admin.</summary>
    Task<IReadOnlyList<QuizAttempt>> GetAttemptsForQuizzesAsync(IReadOnlyCollection<Guid> quizIds, CancellationToken ct = default);
    /// <summary>🆕 (2026-09-12, đợt 10) Đếm lượt làm của MỌI người trên một quiz — dùng để chặn xoá quiz đã có lịch sử.</summary>
    Task<int> CountAttemptsAsync(Guid quizId, CancellationToken ct = default);
    Task<QuizAttempt> AddAttemptAsync(QuizAttempt attempt, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-08-25) Cần cho trang Kết quả (GetQuizAttemptQuery) — trước đây
    /// QuizController.Result() không có cách nào load lại QuizAttempt theo id sau khi Submit
    /// redirect sang, nên trang Result luôn trống. Include Quiz+Questions để dựng lại
    /// QuestionResultDto đầy đủ (topic/explanation) từ AnswersJson đã lưu.
    /// </summary>
    Task<QuizAttempt?> GetAttemptByIdAsync(Guid attemptId, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-19) Bảng xếp hạng: GỘP NGAY TRONG SQL thay vì kéo cả bảng về rồi gộp.
    ///
    /// Cách cũ (GetAllAttemptsSinceAsync, đã xoá ở đợt 17) đọc TOÀN BỘ bảng QuizAttempts về
    /// bộ nhớ chỉ để tính ba con số mỗi người rồi lấy 50 dòng đầu. Đây là trang sinh viên bấm
    /// lại nhiều nhất, nên nó là chỗ sụp trước tiên khi lớp đông lên. SQL Server làm phép gộp
    /// này bằng một lần quét có chỉ mục, trả về vài trăm dòng.
    ///
    /// 🔧 (2026-11-25, đợt 45) Chỉ tính LƯỢT ĐẦU của mỗi bài và bỏ qua bài "Làm lại câu sai" (Quiz.RetryOfAttemptId) —
    /// cùng luật với XP (AttemptScoring.EarnsXp). Lượt nộp lại đã biết đáp án không đo năng lực.
    /// </summary>
    Task<IReadOnlyList<LeaderboardRow>> GetLeaderboardRowsAsync(DateTime? since, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Lượt làm bài KÈM câu hỏi, phục vụ ItemCalibrationJob.
    ///
    /// Khác GetLeaderboardRowsAsync ở chỗ trả về LƯỢT LÀM BÀI kèm Include(Quiz.Questions):
    /// việc hiệu chuẩn cần
    /// biết mỗi lượt đã trả lời những câu NÀO và đáp án đúng là gì, chứ không chỉ điểm số.
    /// Khác GetAllAttemptsByUserAsync ở chỗ lấy của MỌI người dùng — độ khó của một câu hỏi
    /// là thuộc tính chung, học được từ toàn bộ người đã làm nó.
    ///
    /// Bỏ qua các bài THÍCH ỨNG: kho câu hỏi của chúng lớn hơn số câu thực sự được hỏi, nên
    /// những câu chưa bao giờ hiện ra sẽ bị đếm là "trả lời sai" nếu không cẩn thận. Bên gọi
    /// vẫn phải áp AttemptScoring.ShouldCount, nhưng lọc sớm ở đây giúp giảm hẳn lượng dữ liệu.
    /// </summary>
    Task<IReadOnlyList<QuizAttempt>> GetAttemptsForCalibrationAsync(
        DateTime? since, CancellationToken ct = default);
}

/// <summary>Một dòng đã gộp sẵn của bảng xếp hạng. Không phải thực thể — chỉ là kết quả phép gộp.</summary>
public sealed record LeaderboardRow(Guid UserId, int AttemptCount, double AverageScore, int BestScore);

/// <summary>Tóm tắt lượt làm của một quiz cho một người (trang danh sách quiz).</summary>
public sealed record QuizAttemptSummary(Guid QuizId, int Count, int? LastScore);
