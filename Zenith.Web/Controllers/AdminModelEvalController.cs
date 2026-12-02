using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Analysis;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) Trang quản trị ĐÁNH GIÁ MÔ HÌNH ĐIỂM YẾU — số liệu cho chương thực nghiệm của báo cáo.
///
/// Hai nguồn, hai câu hỏi:
///   • Dữ liệu THẬT (phát lại 180 ngày gần nhất, ModelEvaluation): mỗi cách ước lượng mức nắm dự đoán câu trả lời kế
///     tiếp tốt đến đâu — AUC, LogLoss, Brier, ECE, và bảng hiệu chuẩn.
///   • Học sinh MÔ PHỎNG (StudentSimulator): trên sự thật đã biết, dây chuyền có kết luận đúng không — người đoán bị
///     phát hiện, người giỏi làm nhanh không bị gắn oan, người làm lại câu sai không "hết yếu", người quên được nhận ra.
/// Chỉ đọc, không ghi gì. Kế thừa AdminControllerBase ⇒ người không phải Admin nhận 404.
/// </summary>
[Route("admin/model-eval")]
public class AdminModelEvalController : AdminControllerBase
{
    public const int LookbackDays = 180;
    public const int StudentsPerKind = 12;

    public AdminModelEvalController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    public sealed record PageModel(ModelEvaluation.Report Real, ModelEvaluation.Report Simulated,
        IReadOnlyList<StudentSimulator.ScenarioResult> Scenarios, int LookbackDays, int StudentsPerKind);

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var bay = DateTime.UtcNow;
        var luot = await Uow.Quizzes.GetAttemptsForCalibrationAsync(bay.AddDays(-LookbackDays), ct);
        var that = ModelEvaluation.Evaluate(luot.GroupBy(a => a.UserId).Select(g => (IReadOnlyList<QuizAttempt>)g.ToList()));

        var lop = StudentSimulator.Cohort(StudentsPerKind, bay);
        var moPhong = ModelEvaluation.Evaluate(lop.Select(s => (IReadOnlyList<QuizAttempt>)s.AttemptsDesc));
        var kichBan = StudentSimulator.RunScenarios(StudentsPerKind, bay);

        return View("~/Views/AdminModelEval/Index.cshtml", new PageModel(that, moPhong, kichBan, LookbackDays, StudentsPerKind));
    }
}
