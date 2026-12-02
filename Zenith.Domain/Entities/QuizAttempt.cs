using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// Lần làm bài quiz của user.
/// ♻️ EduRAG: Đổi tên từ Submission → QuizAttempt, giữ TimeTakenSeconds (≡ TimeSpent).
/// CRITICAL: TimeTakenSeconds dùng cho IsSuspectedGuessing — frontend PHẢI gửi lên.
///           Nếu < 45s + score thấp → WeaknessEngine phát hiện đoán mò.
/// AnswersJson: {"questionId": "selectedAnswer", ...}
/// </summary>
public class QuizAttempt : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid QuizId { get; set; }
    public int Score { get; set; }                                    // 0–100
    public int CorrectCount { get; set; }
    public int TotalCount { get; set; }
    public int TimeTakenSeconds { get; set; }                        // ♻️ EduRAG TimeSpent — CRITICAL cho WeaknessEngine
    public string AnswersJson { get; set; } = "{}";                  // {"questionId":"selectedAnswer",...}
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;

    // ── 🆕 (2026-09-18, đợt 15) DỮ LIỆU ĐỂ CHẨN ĐOÁN, không chỉ để chấm điểm ─────────────

    /// <summary>
    /// Bài này có bị HẾT GIỜ không.
    ///
    /// Giá trị này vốn đã được tính lúc nộp (SubmitQuizCommand đối chiếu cờ của trình duyệt với
    /// TimeTakenSeconds) nhưng chỉ dùng để chọn một câu nhận xét rồi VỨT ĐI. Hậu quả: câu chưa
    /// kịp làm bị ghi nhận y như câu làm sai, và phân tích điểm yếu kết luận "bạn không biết"
    /// cho phần người học đơn giản là chưa đọc tới.
    /// </summary>
    public bool RanOutOfTime { get; set; }

    /// <summary>
    /// Thời gian làm TỪNG CÂU, dạng JSON {"questionId": số_mili_giây}.
    ///
    /// ━━ VÌ SAO LÀ JSON CHỨ KHÔNG PHẢI BẢNG RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Một bảng QuestionResponse chuẩn hoá sẽ sạch hơn về mô hình, nhưng kéo theo thực thể mới,
    /// cấu hình mới, kho dữ liệu mới và một migration lớn hơn hẳn — trong khi dữ liệu này luôn
    /// được đọc CÙNG LÚC với AnswersJson và không bao giờ được truy vấn độc lập. Đi cùng cặp
    /// với AnswersJson (cùng khoá, cùng vòng đời, cùng cách đọc tha lỗi) là lựa chọn cân xứng.
    ///
    /// NULL với mọi lượt làm trước đợt này — nơi đọc phải chịu được điều đó và lặng lẽ bỏ qua
    /// phần chẩn đoán theo thời gian, chứ không được coi là "0 giây".
    /// </summary>
    public string? QuestionTimingsJson { get; set; }

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Người học tự báo độ chắc chắn từng câu — JSON {"questionId": 1 (chắc) | 0 (phân vân)}.
    ///
    /// Một chạm sau mỗi câu, không bắt buộc. Ghép với đúng/sai cho bốn ô mà điểm số không phân biệt được:
    ///   đúng + chắc = đã nắm · đúng + phân vân = lung lay/đoán trúng · sai + chắc = HIỂU NHẦM · sai + phân vân = chưa nắm.
    /// Ba trong bảy yếu tố chẩn đoán vì thế chuyển từ SUY ĐOÁN sang QUAN SÁT (certainty-based marking, Gardner-Medwin).
    /// Câu không bấm thì không có khoá — nơi đọc coi là "không rõ", tuyệt đối không coi là "phân vân".
    /// </summary>
    public string? ConfidenceJson { get; set; }

    // Navigation
    public User User { get; set; } = null!;
    public Quiz Quiz { get; set; } = null!;
}
