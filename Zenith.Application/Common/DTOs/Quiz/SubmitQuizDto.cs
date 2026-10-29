namespace Zenith.Application.Common.DTOs.Quiz;
/// <summary>CRITICAL: TimeTakenSeconds bắt buộc — IsSuspectedGuessing dùng &lt; 45s. ♻️ EduRAG</summary>
public class SubmitQuizDto
{
    public Guid QuizId { get; set; }
    public int TimeTakenSeconds { get; set; }   // Frontend PHẢI gửi — không được để 0
    public Dictionary<Guid, string> Answers { get; set; } = new();

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Bài này bị HẾT GIỜ và tự nộp, chứ không phải người học chủ động
    /// bấm nộp.
    ///
    /// Chỉ có ý nghĩa với đề thi thử. Sai vì KHÔNG BIẾT và sai vì KHÔNG KỊP cần hai cách khắc
    /// phục hoàn toàn khác nhau, mà nhìn con số điểm thì không phân biệt được — đây chính là
    /// giá trị riêng của chế độ thi thử so với quiz thường.
    ///
    /// ⚠️ Đây là dữ liệu do TRÌNH DUYỆT tự khai, không phải sự thật kiểm chứng được: người
    /// dùng hoàn toàn có thể gửi true/false tuỳ ý. Chấp nhận được vì nó CHỈ ảnh hưởng tới câu
    /// nhận xét hiển thị cho chính họ, không ảnh hưởng điểm số, XP hay dữ liệu hiệu chuẩn.
    /// Máy chủ vẫn có TimeTakenSeconds để đối chiếu nếu sau này cần chặt hơn.
    /// </summary>
    public bool RanOutOfTime { get; set; }

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) Thời gian làm TỪNG CÂU, JSON {"questionId": mili_giây}.
    ///
    /// Cũng là dữ liệu TỰ KHAI như RanOutOfTime, và cũng chấp nhận được vì cùng một lý do: nó
    /// chỉ dùng để chẩn đoán cho chính người gửi ("bạn sai vì ẩu hay vì chưa nắm?"), không
    /// đụng tới điểm số, XP hay dữ liệu hiệu chuẩn độ khó — tức là không có gì để gian lận.
    ///
    /// Rỗng/null là bình thường: trình duyệt cũ, JavaScript tắt, hoặc lượt làm trước đợt này.
    /// Nơi đọc phải im lặng bỏ qua phần chẩn đoán, KHÔNG được hiểu là "làm 0 giây".
    /// </summary>
    public string? QuestionTimingsJson { get; set; }
}