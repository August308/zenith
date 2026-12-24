using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Admin;
using Zenith.Application.Features.Evaluation;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Trang quản trị ĐÁNH GIÁ: bộ câu hỏi đo truy hồi RAG, kết quả so ba
/// cấu hình, và bảng số đo hiệu năng NF-P.
///
/// Đây là trang sinh ra SỐ LIỆU cho chương thực nghiệm của báo cáo — thứ mà đặc tả mục 6.3 ghi
/// là "chưa có". Controller chỉ nối dữ liệu: độ đo ở RagEvalMetrics, việc chạy ở RagEvalJob,
/// số hiệu năng ở PerfStats.
///
/// Kế thừa AdminControllerBase ⇒ người không phải Admin nhận 404 cho mọi action ở đây.
/// </summary>
[Route("admin/eval")]
// 🆕 (2026-12-24, đợt 61) Thuộc nhóm mục phụ: công tắc Features:Extras tắt ⇒ 404 (FeatureGateMiddleware).
[Zenith.Web.Helpers.ExtraFeature]
public class AdminEvalController : AdminControllerBase
{
    /// <summary>Số ngày gần nhất lấy báo cáo bám nguồn của câu trả lời thật.</summary>
    private const int SoNgayBamNguon = 30;
    private const int ToiDaBaoCaoBamNguon = 2000;

    private readonly IBackgroundJobService _jobs;
    private readonly IRerankService _rerank;

    public AdminEvalController(ICurrentUserService currentUser, IUnitOfWork uow,
        IBackgroundJobService jobs, IRerankService rerank) : base(currentUser, uow)
    {
        _jobs = jobs;
        _rerank = rerank;
    }

    /// <summary>
    /// Tài liệu Admin được đánh giá: của chính mình, hoặc tài liệu khoá học (do Admin nào tải
    /// lên cũng được — đó là tài liệu chung của hệ thống). Không cho đánh giá trên tài liệu cá
    /// nhân của sinh viên: muốn đo thì Admin không cần đọc đồ riêng của người khác.
    /// </summary>
    private async Task<List<Document>> TaiLieuDuocDanhGiaAsync(CancellationToken ct)
    {
        var toi = CurrentUser.UserId!.Value;
        return (await Uow.Documents.FindAsync(
                d => d.Status == DocumentStatus.Ready && (d.UserId == toi || d.CourseId != null), ct))
            .OrderByDescending(d => d.CreatedAt).ToList();
    }

    private async Task<Document?> LayTaiLieuAsync(Guid id, CancellationToken ct)
        => (await TaiLieuDuocDanhGiaAsync(ct)).FirstOrDefault(d => d.Id == id);

    [HttpGet("")]
    public async Task<IActionResult> Index(Guid? doc = null, CancellationToken ct = default)
    {
        var ds = await TaiLieuDuocDanhGiaAsync(ct);
        var vm = new EvalPageViewModel
        {
            Documents = ds.Select(d => new EvalPageViewModel.DocOption(d.Id, d.Title, d.TotalChunks, d.CourseId != null)).ToList(),
            RerankEnabled = _rerank.IsEnabled,
            Perf = PerfStats.Snapshot(),
            GroundingDays = SoNgayBamNguon
        };
        vm.Selected = doc is Guid id ? vm.Documents.FirstOrDefault(d => d.Id == id) : vm.Documents.FirstOrDefault();

        if (vm.Selected != null)
        {
            var ma = vm.Selected.Id;
            vm.Questions = (await Uow.EvalQuestions.FindAsync(q => q.DocumentId == ma, ct))
                .OrderBy(q => q.ExpectedChunkIndex).ThenBy(q => q.CreatedAt).Select(EvalQuestionInfo.From).ToList();
            var cacLuot = (await Uow.EvalRuns.FindAsync(r => r.DocumentId == ma, ct))
                .OrderByDescending(r => r.CreatedAt).Take(10).ToList();
            // Báo cáo đọc từ ResultJson của entity TRƯỚC khi chuyển sang bản đọc (bản đọc không mang JSON thô).
            var xongGanNhat = cacLuot.FirstOrDefault(r => r.Status == EvalRunStatus.Done);
            vm.Report = RagEvalReport.Parse(xongGanNhat?.ResultJson);
            vm.Runs = cacLuot.Select(EvalRunInfo.From).ToList();
            vm.LatestDone = xongGanNhat == null ? null : EvalRunInfo.From(xongGanNhat);
        }

        var tu = DateTime.UtcNow.AddDays(-SoNgayBamNguon);
        vm.Grounding = GroundednessStats.Summarize(await Uow.Chats.GetRecentGroundednessAsync(tu, ToiDaBaoCaoBamNguon, ct));

        return View(vm);
    }

    /// <summary>
    /// Trạng thái gọn cho trang tự hỏi lại: số câu hỏi hiện có và tiến độ lượt đang chạy. Trang
    /// tải lại khi một trong hai đổi — nhờ vậy câu hỏi sinh nền hiện dần mà không cần SignalR.
    /// </summary>
    [HttpGet("state")]
    public async Task<IActionResult> State(Guid doc, CancellationToken ct)
    {
        if (await LayTaiLieuAsync(doc, ct) == null) return NotFound();

        var soCau = await Uow.EvalQuestions.CountAsync(q => q.DocumentId == doc, ct);
        var moiNhat = (await Uow.EvalRuns.FindAsync(r => r.DocumentId == doc, ct))
            .OrderByDescending(r => r.CreatedAt).FirstOrDefault();

        return Json(new
        {
            questions = soCau,
            runId = moiNhat?.Id,
            status = moiNhat?.Status,
            done = moiNhat?.DoneQuestions ?? 0,
            total = moiNhat?.TotalQuestions ?? 0
        });
    }

    [HttpPost("generate")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(Guid documentId, int count, CancellationToken ct)
    {
        var doc = await LayTaiLieuAsync(documentId, ct);
        if (doc == null) return NotFound();

        var soCau = EvalQuestionGenerator.ClampCount(count);
        _jobs.EnqueueEvalQuestionGeneration(doc.Id, soCau);
        await Uow.ActivityLogs.LogAsync(CurrentUser.UserId!.Value, $"EvalGenerate:{doc.Id}:{soCau}", null, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đang sinh tối đa {soCau} câu hỏi ở nền — câu hỏi sẽ hiện dần trong danh sách bên dưới (khoảng nửa phút đến hai phút).";
        return RedirectToAction(nameof(Index), new { doc = doc.Id });
    }

    [HttpPost("add")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(Guid documentId, string? question, int expectedChunk, string? answer, CancellationToken ct)
    {
        var doc = await LayTaiLieuAsync(documentId, ct);
        if (doc == null) return NotFound();

        var loi = EvalQuestionGenerator.ValidateManual(question, expectedChunk, doc.TotalChunks);
        if (loi != null)
        {
            TempData["Error"] = loi;
            return RedirectToAction(nameof(Index), new { doc = doc.Id });
        }

        var dapAn = (answer ?? "").Trim();
        await Uow.EvalQuestions.AddAsync(new EvalQuestion
        {
            DocumentId = doc.Id,
            Question = question!.Trim(),
            ExpectedAnswer = dapAn.Length > EvalQuestionGenerator.MaxAnswerChars ? dapAn[..EvalQuestionGenerator.MaxAnswerChars] : dapAn,
            ExpectedChunkIndex = expectedChunk,
            IsSynthetic = false
        }, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = "Đã thêm câu hỏi.";
        return RedirectToAction(nameof(Index), new { doc = doc.Id });
    }

    [HttpPost("delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var cau = await Uow.EvalQuestions.GetByIdAsync(id, ct);
        if (cau == null || await LayTaiLieuAsync(cau.DocumentId, ct) == null) return NotFound();

        await Uow.EvalQuestions.DeleteAsync(cau, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = "Đã xoá câu hỏi.";
        return RedirectToAction(nameof(Index), new { doc = cau.DocumentId });
    }

    [HttpPost("clear")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Clear(Guid documentId, CancellationToken ct)
    {
        var doc = await LayTaiLieuAsync(documentId, ct);
        if (doc == null) return NotFound();

        // FindAsync trả thực thể KHÔNG theo dõi; DeleteAsync (DbSet.Remove) tự gắn lại ở trạng
        // thái Deleted nên xoá được mà không cần nạp lại từng dòng.
        var tatCa = await Uow.EvalQuestions.FindAsync(q => q.DocumentId == documentId, ct);
        foreach (var cau in tatCa) await Uow.EvalQuestions.DeleteAsync(cau, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã xoá {tatCa.Count} câu hỏi của tài liệu này. Các lượt chạy cũ vẫn giữ kết quả.";
        return RedirectToAction(nameof(Index), new { doc = documentId });
    }

    [HttpPost("run")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Run(Guid documentId, CancellationToken ct)
    {
        var doc = await LayTaiLieuAsync(documentId, ct);
        if (doc == null) return NotFound();

        var soCau = await Uow.EvalQuestions.CountAsync(q => q.DocumentId == documentId, ct);
        if (soCau == 0)
        {
            TempData["Error"] = "Bộ câu hỏi đang rỗng — sinh tự động hoặc thêm tay trước khi chạy.";
            return RedirectToAction(nameof(Index), new { doc = documentId });
        }

        // MỘT lượt chạy tại một thời điểm cho TOÀN hệ thống, không chỉ cho tài liệu này: hai lượt
        // song song tranh nhau 10 suất xếp hạng lại mỗi phút, cả hai đều chậm gấp đôi và độ trễ
        // đo được của cả hai đều bẩn.
        var dangChay = (await Uow.EvalRuns.FindAsync(
                r => r.Status == EvalRunStatus.Queued || r.Status == EvalRunStatus.Running, ct))
            // Lượt "đang chạy" quá một giờ là lượt đã chết cùng tiến trình (tắt ứng dụng giữa
            // chừng) — không để nó khoá nút Chạy mãi mãi.
            .Where(r => r.CreatedAt > DateTime.UtcNow.AddHours(-1)).ToList();
        if (dangChay.Count > 0)
        {
            TempData["Error"] = "Đang có một lượt đánh giá chạy dở. Chờ nó xong rồi chạy lượt mới.";
            return RedirectToAction(nameof(Index), new { doc = documentId });
        }

        var run = new EvalRun
        {
            DocumentId = documentId,
            UserId = CurrentUser.UserId!.Value,
            Status = EvalRunStatus.Queued,
            TotalQuestions = soCau
        };
        await Uow.EvalRuns.AddAsync(run, ct);
        await Uow.ActivityLogs.LogAsync(CurrentUser.UserId!.Value, $"EvalRun:{documentId}:{soCau}", null, ct);
        await Uow.SaveChangesAsync(ct);

        _jobs.EnqueueEvalRun(run.Id);

        TempData["Success"] = _rerank.IsEnabled
            ? $"Đã xếp hàng lượt đánh giá {soCau} câu. Khoá xếp hạng lại giới hạn theo phút nên lượt này mất khoảng {Math.Max(1, (int)Math.Ceiling(soCau / 9.0))} phút — trang tự cập nhật tiến độ."
            : $"Đã xếp hàng lượt đánh giá {soCau} câu. Xếp hạng lại đang TẮT nên cột thứ ba sẽ trống.";
        return RedirectToAction(nameof(Index), new { doc = documentId });
    }

    [HttpGet("csv/{runId:guid}")]
    public async Task<IActionResult> Csv(Guid runId, CancellationToken ct)
    {
        var run = await Uow.EvalRuns.GetByIdAsync(runId, ct);
        if (run == null || await LayTaiLieuAsync(run.DocumentId, ct) == null) return NotFound();

        var baoCao = RagEvalReport.Parse(run.ResultJson);
        if (baoCao == null) return NotFound();

        var ten = $"zenith-danh-gia-rag-{VietnamTime.FromUtc(run.CreatedAt):yyyyMMdd-HHmm}.csv";
        return File(CsvBuilder.ToFileBytes(RagEvalReport.ToCsv(baoCao)), "text/csv; charset=utf-8", ten);
    }

    [HttpGet("perf.csv")]
    public IActionResult PerfCsv()
    {
        var csv = CsvBuilder.Build(
            new[] { "Thao tác", "Mốc (ms)", "Số lần", "Vượt mốc", "p50 (ms)", "p95 (ms)", "Lớn nhất (ms)", "Trung bình (ms)", "Số mẫu giữ lại" },
            PerfStats.Snapshot().Select(r => (IEnumerable<string?>)new[]
            {
                r.Operation, r.BudgetMs.ToString(), r.Count.ToString(), r.OverBudget.ToString(),
                r.P50Ms.ToString(), r.P95Ms.ToString(), r.MaxMs.ToString(),
                r.MeanMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), r.Samples.ToString()
            }));

        return File(CsvBuilder.ToFileBytes(csv), "text/csv; charset=utf-8",
            $"zenith-hieu-nang-{VietnamTime.Now:yyyyMMdd-HHmm}.csv");
    }

    [HttpPost("perf/reset")]
    [ValidateAntiForgeryToken]
    public IActionResult PerfReset(Guid? doc = null)
    {
        PerfStats.Reset();
        TempData["Success"] = "Đã xoá số đo hiệu năng — các thao tác từ giờ được đo lại từ đầu.";
        return RedirectToAction(nameof(Index), new { doc });
    }
}
