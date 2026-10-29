namespace Zenith.Application.Common.Interfaces;

public interface IBackgroundJobService
{
    void EnqueueDocumentProcessing(Guid documentId);

    /// <summary>🆕 (2026-10-07, đợt 23) Sinh câu hỏi đánh giá RAG cho một tài liệu (chạy nền).</summary>
    void EnqueueEvalQuestionGeneration(Guid documentId, int count);

    /// <summary>🆕 (2026-10-07, đợt 23) Chạy một lượt đánh giá RAG đã tạo sẵn dòng EvalRun.</summary>
    void EnqueueEvalRun(Guid runId);
}
