using Zenith.Domain.Entities;

namespace Zenith.Web.Models;

/// <summary>
/// 🆕 (2026-09-01) Mô hình cho màn làm bài.
///
/// Trước đây Take.cshtml dùng tuple <c>(Quiz, Question, int, int)</c>. Đủ dùng khi trang chỉ
/// cần biết "câu thứ mấy trên mấy câu", nhưng chế độ thích ứng cần thêm bốn thông tin nữa
/// (đang ở chế độ nào, đã trả lời những gì, mức khó hiện tại, đã phải câu cuối chưa). Nhồi
/// tiếp vào tuple thì trong view sẽ thành <c>Model.Item5</c>, <c>Model.Item6</c> — không ai
/// đọc nổi. Một lớp có tên đàng hoàng rẻ hơn nhiều so với việc đó.
/// </summary>
public class TakeQuizViewModel
{
    public Quiz Quiz { get; set; } = null!;
    public Question Question { get; set; } = null!;

    /// <summary>Số thứ tự câu đang làm, bắt đầu từ 0.</summary>
    public int QuestionIndex { get; set; }

    /// <summary>Tổng số câu người học phải làm trong lượt này.</summary>
    public int TotalQuestions { get; set; }

    /// <summary>Bài này có chạy chế độ thích ứng không.</summary>
    public bool IsAdaptive { get; set; }

    /// <summary>
    /// Các câu đã trả lời trong lượt hiện tại, dạng JSON {"questionId":"đáp án"}.
    /// CHỈ dùng cho chế độ thích ứng: máy chủ phải biết đã trả lời gì mới chọn được câu tiếp
    /// theo. Bài thường vẫn giữ nguyên cơ chế cũ (sessionStorage phía trình duyệt).
    /// </summary>
    public string AnswersJson { get; set; } = "{}";

    /// <summary>Mức khó của câu đang hiển thị (1–3).</summary>
    public int DifficultyLevel { get; set; } = 2;

    /// <summary>Đây có phải câu cuối của lượt không — quyết định nút "Câu tiếp" hay "Nộp bài".</summary>
    public bool IsLastQuestion { get; set; }

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) Năng lực θ ước lượng được (thang logit), chỉ có nghĩa khi
    /// <see cref="UsesIrt"/> = true.
    /// </summary>
    public double Ability { get; set; }

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) Lượt này có đang chọn câu theo mô hình IRT không, hay vẫn chạy
    /// bậc thang cũ vì kho câu hỏi chưa có câu nào được hiệu chuẩn.
    ///
    /// View dựa vào cờ này để KHÔNG trưng ra con số ước lượng khi nó chưa được đo — hiện một
    /// chỉ số năng lực bịa ra thì tệ hơn hẳn là không hiện gì.
    /// </summary>
    public bool UsesIrt { get; set; }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Số mili-giây ĐÃ TRÔI của lượt làm bài, tính ở máy chủ từ mốc
    /// QuizStart. Trình duyệt dựng đồng hồ bằng "bây giờ − số này".
    ///
    /// Gửi khoảng đã trôi chứ không gửi thời điểm bắt đầu: đồng hồ máy người dùng lệch 5 phút so
    /// với máy chủ là chuyện thường, và trừ hai mốc lấy từ hai đồng hồ khác nhau sẽ cho một đề
    /// thi thử 30 phút còn 25 hoặc 35 phút tuỳ máy. Khoảng thời gian thì không phụ thuộc ai
    /// đang chỉnh giờ ra sao.
    /// </summary>
    public long ElapsedMs { get; set; }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) true ⇒ request này vừa MỞ một lượt mới: trình duyệt phải xoá đáp
    /// án và thời gian từng câu còn sót của lượt cũ trong sessionStorage. Xem ExamClock.OnOpen.
    /// </summary>
    public bool FreshStart { get; set; }
}
