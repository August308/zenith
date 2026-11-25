using Zenith.Application.Common;
using Zenith.Application.Features.Evaluation;
using Zenith.Domain.Entities;

namespace Zenith.Web.Models;

/// <summary>🆕 (2026-10-07, đợt 23) Dữ liệu cho trang /admin/eval (Views/AdminEval/Index.cshtml).</summary>
public class EvalPageViewModel
{
    public sealed record DocOption(Guid Id, string Title, int TotalChunks, bool InCourse);

    public List<DocOption> Documents { get; set; } = new();
    public DocOption? Selected { get; set; }

    public List<EvalQuestionInfo> Questions { get; set; } = new();
    public int SyntheticCount => Questions.Count(q => q.IsSynthetic);
    public int ManualCount => Questions.Count - SyntheticCount;

    /// <summary>Các lượt chạy của tài liệu đang chọn, mới nhất trước.</summary>
    public List<EvalRunInfo> Runs { get; set; } = new();

    /// <summary>Lượt đang chờ hoặc đang chạy (nếu có) — trang hỏi tiến độ định kỳ khi khác null.</summary>
    public EvalRunInfo? ActiveRun => Runs.FirstOrDefault(r => EvalRunStatus.IsActive(r.Status));

    /// <summary>Lượt ĐÃ XONG mới nhất và báo cáo của nó.</summary>
    public EvalRunInfo? LatestDone { get; set; }
    public RagEvalReport.Report? Report { get; set; }

    public bool RerankEnabled { get; set; }

    // ── Số đo hiệu năng (không phụ thuộc tài liệu đang chọn) ──
    public IReadOnlyList<PerfStats.Row> Perf { get; set; } = Array.Empty<PerfStats.Row>();
    public GroundednessStats.Summary Grounding { get; set; } = GroundednessStats.Summarize(Array.Empty<string?>());
    public int GroundingDays { get; set; }
}
