using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) HỒ SƠ MỘT ĐIỂM YẾU — đơn vị của "vòng chữa".
///
/// ━━ VÌ SAO CẦN BẢNG NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// August: "yếu chủ đề này mà làm đi làm lại cùng bộ câu thì cũng điểm cao thôi, đâu có khắc phục hoàn toàn".
/// Trước đợt 29 điểm yếu chỉ là một con số suy ra mỗi lần mở trang — không có gì nhớ rằng người học ĐANG chữa
/// chủ đề nào, đã qua bước nào, khi nào phải kiểm lại. Muốn khắc phục BỀN thì phải có trạng thái:
///   Phát hiện → Đang chữa → Đạt tạm (qua 5 câu MỚI) → Đã vững (qua kiểm lại sau 1 · 3 · 7 ngày) → (Tái phát).
/// Luật chuyển trạng thái nằm ở RemediationPolicy (thuần, có test); bảng này chỉ GHI trạng thái.
///
/// Kho câu mới của ca này là một Quiz ẨN (<see cref="PoolQuizId"/>, IsActive = false, IsAdaptive = true): mỗi
/// lần kiểm là một lượt làm bài THẬT trên vài câu của kho — nên kết quả tự chảy vào phân tích điểm yếu, hiệu chuẩn
/// độ khó, báo cáo tuần như mọi quiz khác, không cần đường ghi riêng. IsAdaptive = true để những câu CHƯA được
/// hỏi trong kho không bị tính là sai (cùng luật với quiz thích ứng — AttemptScoring.ShouldDiagnose).
///
/// Enum (yếu tố, giai đoạn) lưu dạng int: định nghĩa nằm ở tầng Application (WeaknessDiagnosis.Factor,
/// RemediationPolicy.Stage) cùng chỗ với luật dùng chúng.
/// </summary>
public class WeaknessCase : BaseEntity
{
    public Guid UserId { get; set; }

    /// <summary>Tên chủ đề đã chuẩn hoá (TopicCanonicalizer) — khoá logic của ca cùng với UserId.</summary>
    public string Topic { get; set; } = string.Empty;

    /// <summary>Tài liệu chủ đề xuất hiện nhiều nhất — để giảng và sinh câu từ đúng tài liệu đó.</summary>
    public Guid? DocumentId { get; set; }

    /// <summary>Yếu tố chính lúc mở ca (WeaknessDiagnosis.Factor).</summary>
    public int Factor { get; set; }

    /// <summary>Giai đoạn (RemediationPolicy.Stage).</summary>
    public int Stage { get; set; }

    /// <summary>Bằng chứng lúc mở ca (JSON: các câu "vì sao" bằng số của chính người học) — hiện ở bước ① phiên chữa.</summary>
    public string? EvidenceJson { get; set; }

    /// <summary>Quiz ẩn chứa kho câu mới của ca. Null = chưa sinh được (AI lỗi) — trang ca cho nút "Sinh lại".</summary>
    public Guid? PoolQuizId { get; set; }

    /// <summary>Bài giảng đã soạn (lưu lại để tải lại trang không tốn thêm lượt AI).</summary>
    public string? LessonText { get; set; }

    /// <summary>Số lần đã giảng (1 = lần đầu). Dùng TutorPolicy.StyleFor để đổi cách giảng khi kiểm trượt.</summary>
    public int LessonAttempt { get; set; }

    /// <summary>Bài tự giải thích gần nhất của người học + điểm (0–100) + nhận xét của AI.</summary>
    public string? ExplanationText { get; set; }
    public int? ExplanationScore { get; set; }
    public string? ExplanationFeedback { get; set; }

    /// <summary>Số lần kiểm TRỄ đã qua (0..3 tương ứng sau 1 · 3 · 7 ngày).</summary>
    public int CheckRound { get; set; }

    /// <summary>Hạn kiểm lại kế tiếp (UTC). Null = không có lượt kiểm trễ nào đang chờ.</summary>
    public DateTime? NextCheckAt { get; set; }

    /// <summary>Các câu (Question.Id) của lượt kiểm đang mở — giữ cố định để tải lại trang không đổi câu.</summary>
    public string? PendingCheckJson { get; set; }

    public DateTime? LastCheckAt { get; set; }
    public DateTime? MasteredAt { get; set; }
    public int RelapseCount { get; set; }

    /// <summary>Đúng câu CŨ nhưng sai câu MỚI cùng ý ⇒ "thuộc đáp án, chưa hiểu" (RemediationPolicy.IsRote).</summary>
    public bool RoteFlag { get; set; }
}
