using Hangfire;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Infrastructure.Services.Background;

public class HangfireBackgroundJobService : IBackgroundJobService
{
    public void EnqueueDocumentProcessing(Guid documentId)
        => BackgroundJob.Enqueue<DocumentProcessingJob>(j => j.ProcessAsync(documentId));

    // 🆕 (2026-10-07, đợt 23) Bộ đánh giá RAG — xem RagEvalJob.
    public void EnqueueEvalQuestionGeneration(Guid documentId, int count)
        => BackgroundJob.Enqueue<RagEvalJob>(j => j.GenerateQuestionsAsync(documentId, count));

    public void EnqueueEvalRun(Guid runId)
        => BackgroundJob.Enqueue<RagEvalJob>(j => j.RunAsync(runId));
}
