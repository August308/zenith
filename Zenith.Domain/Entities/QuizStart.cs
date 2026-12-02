using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Dấu mốc "người này BẮT ĐẦU làm bài này lúc nào" — ghi ở MÁY CHỦ.
///
/// ━━ LỖ HỔNG NÓ VÁ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt 23, thời gian làm bài là con số TRÌNH DUYỆT tự khai lúc nộp (TimeTakenSeconds),
/// và đồng hồ đếm ngược của đề thi thử chỉ chạy bằng JavaScript. Hai hệ quả:
///   • tải lại trang là đồng hồ quay về đầu — đề 30 phút làm bao lâu cũng được;
///   • gửi tay một request với TimeTakenSeconds = 5 là có ngay "làm xong trong 5 giây", con
///     số đi thẳng vào phân tích điểm yếu (nhịp làm bài) và bảng thi đấu.
///
/// Nay lúc mở trang làm bài máy chủ ghi một dòng ở đây; lúc nộp, thời gian làm bài = giờ máy
/// chủ lúc nộp − <see cref="StartedAt"/>. Trình duyệt vẫn đếm ngược để người học nhìn, nhưng
/// không còn là nguồn sự thật. Luật tính nằm ở ExamClock (hàm thuần, có test).
///
/// Bảng riêng chứ không phải cột trên QuizAttempt: lúc bắt đầu thì CHƯA có lượt làm nào —
/// QuizAttempt chỉ được tạo khi nộp.
/// </summary>
public class QuizStart : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid QuizId { get; set; }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Thời điểm lượt này được nộp. null = đang làm dở. Một dấu mốc chỉ dùng cho MỘT lần nộp —
    /// nộp xong mà làm lại thì mở trang sẽ tạo dấu mốc mới.
    /// </summary>
    public DateTime? ConsumedAt { get; set; }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Bài THÍCH ỨNG: các câu đã chốt, theo thứ tự trả lời (JSON — xem
    /// Application/Features/Quizzes/AdaptiveProgress). NULL với bài thường.
    ///
    /// Trước đợt 45 danh sách này nằm ở trình duyệt và đi kèm mỗi request, nên người làm bài sửa được đáp án cũ rồi
    /// nhìn năng lực ước lượng đổi theo để dò đáp án đúng. Giữ ở máy chủ thì câu đã trả lời là đã chốt.
    /// </summary>
    public string? AdaptiveAnswersJson { get; set; }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Bài THÍCH ỨNG: câu máy chủ đang chờ người học trả lời. Chỉ đáp án cho ĐÚNG câu này mới được
    /// nhận. Là concurrency token (QuizStartConfiguration): hai request "Câu tiếp" song song cho cùng một câu thì
    /// request đến sau không ghi đè được — nếu không, gửi song song A và B rồi so hai con số năng lực trả về vẫn dò ra
    /// đáp án đúng.
    /// </summary>
    public Guid? ServedQuestionId { get; set; }
}
