using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Một LƯỢT chạy bộ đánh giá RAG trên một tài liệu.
///
/// Chạy nền bằng Hangfire (RagEvalJob) vì khoá Cohere dùng thử chỉ cho 10 lượt xếp hạng lại
/// mỗi phút: 30 câu hỏi mất ít nhất ba phút, không thể nằm trong một request. Trang quản trị
/// đọc <see cref="DoneQuestions"/>/<see cref="TotalQuestions"/> để vẽ tiến độ.
/// </summary>
public class EvalRun : BaseEntity
{
    public Guid DocumentId { get; set; }
    public Document? Document { get; set; }

    /// <summary>Admin bấm chạy.</summary>
    public Guid UserId { get; set; }

    /// <summary>Một trong các hằng <see cref="EvalRunStatus"/>.</summary>
    public string Status { get; set; } = EvalRunStatus.Queued;

    public int TotalQuestions { get; set; }
    public int DoneQuestions { get; set; }

    /// <summary>Báo cáo đầy đủ (RagEvalReport.Report dạng JSON). null khi chưa xong.</summary>
    public string? ResultJson { get; set; }

    public string? ErrorMessage { get; set; }
    public DateTime? FinishedAt { get; set; }
}

/// <summary>
/// Trạng thái lượt chạy. Dùng hằng chuỗi thay vì enum: cột chỉ có bốn giá trị, đọc thẳng trong
/// SQL được khi gỡ lỗi, và không kéo thêm một enum thứ tám vào Domain cho một tính năng quản trị.
/// </summary>
public static class EvalRunStatus
{
    public const string Queued  = "Queued";
    public const string Running = "Running";
    public const string Done    = "Done";
    public const string Failed  = "Failed";

    public static bool IsActive(string? status) => status == Queued || status == Running;
}
