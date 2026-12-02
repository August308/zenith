namespace Zenith.Application.Common.DTOs.Quiz;
public class QuizResultDto
{
    public Guid AttemptId { get; set; }
    public Guid QuizId { get; set; }
    public int Score { get; set; }
    public int CorrectCount { get; set; }
    public int TotalCount { get; set; }
    public int TimeTakenSeconds { get; set; }
    public List<QuestionResultDto> Questions { get; set; } = new();

    // 🆕 (2026-08-29) F-LH-13 — để trang Kết quả khoe được phần thưởng thử thách.
    /// <summary>Bài vừa nộp có phải "Thử thách hằng ngày" của hôm nay không.</summary>
    public bool IsDailyChallenge { get; set; }
    /// <summary>Đã thực sự được nhân đôi XP chưa (là thử thách VÀ nộp trước 12h trưa).</summary>
    public bool DoubleXpAwarded { get; set; }

    /// <summary>
    /// 🔧 (2026-09-11) Đây là lượt nộp lại của một quiz đã làm ⇒ không cộng XP (xem
    /// AttemptScoring.XpForAttempt). Phải báo ra giao diện: nếu không, người học thấy điểm 100
    /// mà XP đứng yên sẽ tưởng hệ thống lỗi.
    /// </summary>
    public bool IsRepeatAttempt { get; set; }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Bài này là bài "Làm lại câu sai" (Quiz.RetryOfAttemptId có giá trị) ⇒ không cộng XP, không
    /// vào bảng xếp hạng. Tách khỏi IsRepeatAttempt vì lượt đầu của bài làm lại KHÔNG phải lượt làm lại.
    /// </summary>
    public bool IsRetryQuiz { get; set; }

    /// <summary>🆕 (2026-09-03, đợt 5) Đây là một ĐỀ THI THỬ.</summary>
    public bool IsMockExam { get; set; }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Nhận xét sau bài thi thử, do MockExamRules.BuildVerdict dựng.
    /// Rỗng với quiz thường — chỉ đề thi thử mới có mốc thời gian để nói chuyện tốc độ.
    /// </summary>
    public string? MockExamVerdict { get; set; }

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) Chẩn đoán "sai vì sao" dựa trên thời gian làm TỪNG CÂU.
    ///
    /// Khác MockExamVerdict ở chỗ: cái kia nhìn CẢ BÀI (hết giờ hay không), cái này nhìn TỪNG
    /// CÂU và tách được "sai vì ẩu" khỏi "sai vì chưa nắm" — hai thứ cần hai cách sửa khác hẳn.
    /// Null hoặc rỗng khi không có số liệu thời gian, hoặc khi không có gì đáng nói: thà im
    /// lặng còn hơn nhận xét bừa.
    /// </summary>
    public string? PaceVerdict { get; set; }
}
public class QuestionResultDto
{
    public Guid QuestionId { get; set; }
    public string Content { get; set; } = string.Empty;
    public string SelectedAnswer { get; set; } = string.Empty;
    public string CorrectAnswer { get; set; } = string.Empty;
    public string? Explanation { get; set; }
    public string Topic { get; set; } = string.Empty;
    public bool IsCorrect { get; set; }

    /// <summary>
    /// 🆕 (2026-09-01) Mức khó của câu (1–3). Cho phép trang Kết quả nói được điều có ích hơn
    /// "sai 3 câu": sai ở câu KHÓ là bình thường, sai ở câu DỄ mới là dấu hiệu hổng kiến thức nền.
    /// </summary>
    public int DifficultyLevel { get; set; } = 2;

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Loại câu hỏi. Trang Kết quả cần biết để hiển thị đúng (câu điền
    /// khuyết không có danh sách lựa chọn để đối chiếu), và MistakeFlashcards cần biết để dựng
    /// mặt trước/mặt sau của thẻ cho đúng dạng.
    /// </summary>
    public Zenith.Domain.Enums.QuestionType Type { get; set; } = Zenith.Domain.Enums.QuestionType.MultipleChoice;
}