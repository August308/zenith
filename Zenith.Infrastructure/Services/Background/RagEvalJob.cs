using Hangfire;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Evaluation;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Infrastructure.Services.Background;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Hai việc nền của BỘ ĐÁNH GIÁ RAG: sinh câu hỏi và chạy đo.
///
/// ━━ VÌ SAO LÀ JOB NỀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Khoá Cohere dùng thử cho 10 lượt xếp hạng lại mỗi phút, mỗi câu hỏi cần một lượt ⇒ 30 câu
/// mất ít nhất ba phút. Sinh 30 câu hỏi là 8 lượt gọi mô hình, mỗi lượt vài giây. Cả hai đều
/// vượt xa thời gian một request nên chạy ở Hangfire; trang /admin/eval hỏi tiến độ định kỳ.
///
/// ━━ KHÔNG TỰ CHẠY LẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// AutomaticRetry = 0 ở cả hai: chạy lại job sinh câu hỏi sẽ sinh TRÙNG (và trả tiền lần hai);
/// chạy lại job đo sẽ ghi đè một lượt đã có kết quả dở. Hỏng thì ghi lỗi vào EvalRun để Admin
/// đọc và tự bấm lại.
///
/// Mọi phép tính nằm ở lớp thuần (RagEvalMetrics, RagEvalReport, EvalQuestionGenerator); đường
/// truy hồi là CHÍNH RagRetrievalService mà lượt chat thật dùng. Job này chỉ nối chúng lại.
/// </summary>
public class RagEvalJob
{
    /// <summary>
    /// Chờ tối đa bao lâu cho MỘT lượt xếp hạng lại. Cửa sổ hạn mức là 60 giây, nên 75 giây là
    /// đủ để chắc chắn có suất nếu không ai khác đang dùng hết hạn mức.
    /// </summary>
    private static readonly TimeSpan ChoXepHangLai = TimeSpan.FromSeconds(75);

    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly RagRetrievalService _retrieval;
    private readonly IRerankService _rerank;
    private readonly ILogger<RagEvalJob> _logger;

    public RagEvalJob(IUnitOfWork uow, IAiService ai, RagRetrievalService retrieval,
        IRerankService rerank, ILogger<RagEvalJob> logger)
    {
        _uow = uow; _ai = ai; _retrieval = retrieval; _rerank = rerank; _logger = logger;
    }

    // ── SINH CÂU HỎI ────────────────────────────────────────────────────────────────────

    [AutomaticRetry(Attempts = 0)]
    public async Task GenerateQuestionsAsync(Guid documentId, int count)
    {
        var doc = await _uow.Documents.GetWithChunksAsync(documentId);
        if (doc == null || doc.Status != DocumentStatus.Ready) return;

        var soCau = EvalQuestionGenerator.ClampCount(count);
        var theoChiSo = doc.Chunks
            .GroupBy(c => c.ChunkIndex)
            .ToDictionary(g => g.Key, g => g.First().Content);

        var dungDuoc = theoChiSo
            .Where(kv => EvalQuestionGenerator.IsEligible(kv.Value))
            .Select(kv => kv.Key).ToList();

        var daCo = (await _uow.EvalQuestions.FindAsync(q => q.DocumentId == documentId))
            .Select(q => q.ExpectedChunkIndex).ToHashSet();

        var chon = EvalQuestionGenerator.PickChunks(dungDuoc, soCau, daCo);
        if (chon.Count == 0)
        {
            _logger.LogInformation("Đánh giá RAG: tài liệu {Id} không còn đoạn nào để đặt câu hỏi", documentId);
            return;
        }

        var tong = 0;
        for (var i = 0; i < chon.Count; i += EvalQuestionGenerator.BatchSize)
        {
            var lo = chon.Skip(i).Take(EvalQuestionGenerator.BatchSize)
                .Select(idx => (Index: idx, Content: theoChiSo[idx])).ToList();
            try
            {
                var raw = await _ai.GenerateTextAsync(
                    EvalQuestionGenerator.BuildPrompt(lo), EvalQuestionGenerator.SystemPrompt);

                var sinhRa = EvalQuestionGenerator.Parse(raw, lo.Select(x => x.Index).ToHashSet());
                foreach (var g in sinhRa)
                {
                    await _uow.EvalQuestions.AddAsync(new EvalQuestion
                    {
                        DocumentId = documentId,
                        Question = g.Question,
                        ExpectedAnswer = g.Answer,
                        ExpectedChunkIndex = g.ChunkIndex,
                        IsSynthetic = true
                    });
                }

                // Lưu SAU MỖI LÔ: trang quản trị thấy câu hỏi hiện dần, và lô sau có hỏng thì các
                // lô trước (đã trả tiền) không mất.
                await _uow.SaveChangesAsync();
                tong += sinhRa.Count;
            }
            catch (Exception ex)
            {
                // Một lô hỏng (mô hình quá tải, JSON méo) không được kéo đổ các lô còn lại.
                _uow.ClearTracking();
                _logger.LogWarning(ex, "Đánh giá RAG: lô câu hỏi bắt đầu ở đoạn {Index} thất bại — bỏ qua lô này", lo[0].Index);
            }
        }

        _logger.LogInformation("Đánh giá RAG: sinh {Count}/{Want} câu hỏi cho tài liệu {Id}", tong, chon.Count, documentId);
    }

    // ── CHẠY ĐO ─────────────────────────────────────────────────────────────────────────

    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(Guid runId)
    {
        var run = await _uow.EvalRuns.GetByIdAsync(runId);
        if (run == null || run.Status != EvalRunStatus.Queued) return;

        try
        {
            var doc = await _uow.Documents.GetByIdAsync(run.DocumentId);
            if (doc == null || doc.Status != DocumentStatus.Ready)
                throw new InvalidOperationException("Tài liệu không còn hoặc chưa ở trạng thái Sẵn sàng.");

            var cauHoi = (await _uow.EvalQuestions.FindAsync(q => q.DocumentId == run.DocumentId))
                .OrderBy(q => q.ExpectedChunkIndex).ThenBy(q => q.CreatedAt).ToList();
            if (cauHoi.Count == 0)
                throw new InvalidOperationException("Bộ câu hỏi đang rỗng.");

            run.Status = EvalRunStatus.Running;
            run.TotalQuestions = cauHoi.Count;
            run.DoneQuestions = 0;
            await _uow.SaveChangesAsync();

            var dong = new List<RagEvalReport.QuestionRow>(cauHoi.Count);
            foreach (var q in cauHoi)
            {
                var kq = await _retrieval.RetrieveForEvalAsync(doc.UserId, doc.Id, q.Question, ChoXepHangLai);

                // Không embed được thường là nghẽn hạn mức tạm thời — thử lại MỘT lần sau 5 giây
                // rồi mới chịu loại câu này khỏi bảng số.
                if (!kq.Embedded)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5));
                    kq = await _retrieval.RetrieveForEvalAsync(doc.UserId, doc.Id, q.Question, ChoXepHangLai);
                }

                dong.Add(new RagEvalReport.QuestionRow
                {
                    Question  = q.Question,
                    Expected  = q.ExpectedChunkIndex,
                    Vector    = kq.VectorOnly.ToList(),
                    Hybrid    = kq.Hybrid.ToList(),
                    Rerank    = kq.HybridRerank.ToList(),
                    VectorMs  = kq.VectorMs,
                    HybridMs  = kq.HybridMs,
                    RerankMs  = kq.RerankMs,
                    RerankRan = kq.RerankRan,
                    Usable    = kq.Embedded
                });

                run.DoneQuestions = dong.Count;
                await _uow.SaveChangesAsync();
            }

            run.ResultJson = RagEvalReport.Serialize(RagEvalReport.Build(dong, _rerank.IsEnabled));
            run.Status = EvalRunStatus.Done;
            run.FinishedAt = DateTime.UtcNow;
            await _uow.SaveChangesAsync();

            _logger.LogInformation("Đánh giá RAG: xong lượt {Run} — {Count} câu hỏi", runId, dong.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Đánh giá RAG: lượt {Run} thất bại", runId);
            try
            {
                // Cùng bài học với DocumentProcessingJob: dọn ChangeTracker trước khi ghi trạng
                // thái lỗi, nếu không lần lưu này lại thử ghi đúng thứ vừa làm hỏng.
                _uow.ClearTracking();
                var hong = await _uow.EvalRuns.GetByIdAsync(runId);
                if (hong != null)
                {
                    hong.Status = EvalRunStatus.Failed;
                    hong.ErrorMessage = ex.Message.Length > 900 ? ex.Message[..900] : ex.Message;
                    hong.FinishedAt = DateTime.UtcNow;
                    await _uow.SaveChangesAsync();
                }
            }
            catch (Exception exGhi)
            {
                _logger.LogError(exGhi, "Đánh giá RAG: không ghi được cả trạng thái Failed cho lượt {Run}", runId);
            }
        }
    }
}
