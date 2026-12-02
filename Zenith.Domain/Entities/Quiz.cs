using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// Bài quiz AI generated từ tài liệu.
/// 🆕 Zenith hoàn toàn — EduRAG quiz gắn với Course/Lesson của giáo viên tạo.
/// Zenith quiz do chính user generate từ document của họ.
/// </summary>
public class Quiz : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid? DocumentId { get; set; }                             // Document nguồn, nullable (quiz thủ công)
    public string Title { get; set; } = string.Empty;
    public int TotalQuestions { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// 🆕 (2026-09-01) Bài này có chạy chế độ THÍCH ỨNG không (độ khó tự chỉnh trong lúc làm).
    /// False = giữ nguyên hành vi cũ: làm tuần tự hết mọi câu theo OrderIndex.
    /// </summary>
    public bool IsAdaptive { get; set; } = false;

    /// <summary>
    /// Số câu THỰC SỰ phải làm trong một lượt thích ứng. Nhỏ hơn TotalQuestions vì kho câu hỏi
    /// cố ý sinh dư (xem AdaptiveQuizEngine.PoolSizeFor) — phải có câu dư thì mới có gì để
    /// chọn theo năng lực. 0 = không áp dụng (bài thường, làm hết).
    /// </summary>
    public int AdaptiveLength { get; set; } = 0;

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Đây là ĐỀ THI THỬ tổng hợp chứ không phải quiz ôn tập thường.
    ///
    /// ━━ VÌ SAO LÀ MỘT CỜ TRÊN Quiz CHỨ KHÔNG PHẢI MỘT THỰC THỂ RIÊNG ━━━━━━━━━━━━━━━━━
    /// Đề thi thử dùng lại NGUYÊN VẸN mọi thứ đã có: cùng bảng Question, cùng QuizAttempt,
    /// cùng đường chấm điểm qua AnswerMatcher, cùng WeaknessEngine phân tích sau bài. Tách ra
    /// một thực thể riêng nghĩa là nhân đôi cả năm thứ đó — và lịch sử dự án đã cho thấy mỗi
    /// lần nhân đôi một quy tắc là một lần chúng lệch nhau (đúng lý do AnswerMatcher ra đời).
    ///
    /// Khác biệt thật giữa đề thi thử và quiz thường chỉ nằm ở TRẢI NGHIỆM: trộn câu từ nhiều
    /// tài liệu, có đếm ngược, không xem đáp án giữa chừng, nộp một lần duy nhất. Đó là những
    /// khác biệt ở tầng trình bày, nên một cờ là biểu diễn đúng.
    /// </summary>
    public bool IsMockExam { get; set; } = false;

    /// <summary>
    /// Giới hạn thời gian tính bằng giây. NULL = không giới hạn (mọi quiz thường).
    ///
    /// ⚠️ Đây là giới hạn PHÍA TRÌNH BÀY, không phải ràng buộc bảo mật. Máy chủ vẫn nhận bài
    /// nộp muộn và vẫn chấm bình thường — cố tình như vậy: người học mất mạng giữa chừng mà
    /// bị huỷ bài thì thiệt hại lớn hơn nhiều so với việc ai đó tự gian lận thời gian trong
    /// chính bài luyện tập của mình. TimeTakenSeconds vẫn được ghi lại nên vẫn thấy được sự
    /// thật khi xem kết quả.
    /// </summary>
    public int? TimeLimitSeconds { get; set; }

    /// <summary>🆕 (2026-09-12, đợt 10) Quiz thuộc khoá học nào (NULL = quiz cá nhân).</summary>
    public Guid? CourseId { get; set; }

    /// <summary>
    /// 🆕 (2026-09-12, đợt 10) Admin đã DUYỆT và phát hành cho sinh viên chưa. Câu hỏi do AI sinh
    /// có thể sai đáp án; sinh viên chỉ thấy quiz khoá học khi cờ này bật, sau khi Admin xem lại.
    /// </summary>
    public bool IsPublished { get; set; }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Bài này do "Làm lại câu sai" tạo ra từ LƯỢT LÀM nào (NULL = bài thường).
    ///
    /// ━━ VÌ SAO CẦN ĐÁNH DẤU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Trước đợt 45 bài làm lại không khác gì một bài mới, nên lượt đầu của nó được trọn XP và được đưa vào bảng xếp
    /// hạng. Mà bài làm lại gồm đúng những câu người học VỪA XEM ĐÁP ÁN ở trang Kết quả ⇒ bấm "Làm lại câu sai" N lần
    /// trên cùng một lượt, nộp đúng hết, là +50 XP mỗi lần, không giới hạn. Có cột này thì:
    ///   • bấm lại trên cùng một lượt trả về đúng bài đã tạo (chỉ mục duy nhất UserId + RetryOfAttemptId);
    ///   • lượt làm bài làm lại không cộng XP và không vào bảng xếp hạng — nó là luyện tập, không phải đo năng lực.
    /// </summary>
    public Guid? RetryOfAttemptId { get; set; }

    // Navigation
    public User User { get; set; } = null!;
    public Document? Document { get; set; }
    public ICollection<Question> Questions { get; set; } = new List<Question>();
    public ICollection<QuizAttempt> Attempts { get; set; } = new List<QuizAttempt>();
}
