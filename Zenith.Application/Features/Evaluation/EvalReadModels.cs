using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Evaluation;

// 🆕 (2026-11-23, đợt 43) Bản ĐỌC cho trang đánh giá RAG (/admin/eval) — view trước đây nhận entity EvalQuestion/EvalRun,
// kéo theo navigation Document và cả ResultJson (báo cáo đã được đọc thành RagEvalReport.Report ở controller).

public sealed record EvalQuestionInfo(Guid Id, string Question, string ExpectedAnswer, int ExpectedChunkIndex, bool IsSynthetic)
{
    public static EvalQuestionInfo From(EvalQuestion q) => new(q.Id, q.Question, q.ExpectedAnswer, q.ExpectedChunkIndex, q.IsSynthetic);
}

public sealed record EvalRunInfo(Guid Id, string Status, int TotalQuestions, int DoneQuestions, string? ErrorMessage,
    DateTime CreatedAt, DateTime? FinishedAt)
{
    public static EvalRunInfo From(EvalRun r) => new(r.Id, r.Status, r.TotalQuestions, r.DoneQuestions, r.ErrorMessage, r.CreatedAt, r.FinishedAt);
}
