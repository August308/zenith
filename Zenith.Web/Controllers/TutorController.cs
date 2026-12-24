using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Exams;
using Zenith.Application.Features.Practice.Commands;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Application.Features.Tutor;
using Zenith.Application.Features.Tutor.Commands;
using Zenith.Application.Features.Tutor.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) GIA SƯ AI THEO PHIÊN — /tutor. Xem TutorPolicy để biết một phiên gồm gì.
///
/// ━━ VÌ SAO MÁY CHỦ KHÔNG GIỮ TRẠNG THÁI PHIÊN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mỗi bước là một endpoint độc lập (giảng / kiểm tra / nộp / củng cố); trạng thái phiên (chủ đề nào,
/// đã giảng mấy lần, đã học những chủ đề nào) nằm ở trình duyệt (tutor.js). Lý do: một phiên chỉ sống
/// vài chục phút, cần thêm một bảng chỉ để giữ thứ đó là nặng nề; còn mọi kết quả ĐÁNG GIỮ thì đã được
/// lưu bởi chính các handler sẵn có — quiz và bài làm (SubmitQuizCommand), thẻ (CreateFlashcardsFrom
/// MistakesCommand), nhật ký học (TutorLesson). Những con số trình duyệt gửi lên (số lần giảng, chủ đề
/// đã học) chỉ ảnh hưởng tới lời gợi ý cho chính người gửi, và đều được kẹp lại ở TutorPolicy.
///
/// Mọi bước gọi AI mang [EnableRateLimiting("ai")] — tức cũng tự vào hạn mức AI theo ngày
/// (ZenithControllerBase.LaActionGoiAi đọc đúng dấu đó).
/// </summary>
// 🆕 (2026-12-24, đợt 61) Thuộc nhóm mục phụ: công tắc Features:Extras tắt ⇒ 404 (FeatureGateMiddleware).
[Zenith.Web.Helpers.ExtraFeature]
public class TutorController : ZenithControllerBase
{
    private readonly GetTutorHomeQueryHandler _home;
    private readonly TutorTeachCommandHandler _teach;
    private readonly GenerateTargetedPracticeCommandHandler _practice;
    private readonly SubmitQuizCommandHandler _submit;
    private readonly CreateFlashcardsFromMistakesCommandHandler _mistakeCards;
    // 🆕 (2026-10-26, đợt 29) Trang chủ Gia sư liệt kê các CA CHỮA đang mở + số câu kiểm lại đến hạn.
    private readonly Zenith.Application.Features.Analysis.Remediation.RemediationService _remediation;

    public TutorController(
        GetTutorHomeQueryHandler home,
        TutorTeachCommandHandler teach,
        GenerateTargetedPracticeCommandHandler practice,
        SubmitQuizCommandHandler submit,
        CreateFlashcardsFromMistakesCommandHandler mistakeCards,
        Zenith.Application.Features.Analysis.Remediation.RemediationService remediation,
        ICurrentUserService currentUser,
        IUnitOfWork uow) : base(currentUser, uow)
    {
        _home = home;
        _teach = teach;
        _practice = practice;
        _submit = submit;
        _mistakeCards = mistakeCards;
        _remediation = remediation;
    }

    // ── Mô hình yêu cầu (JSON) ────────────────────────────────────────────────────────────────

    public sealed class TeachRequest
    {
        public string? Topic { get; set; }
        public Guid? DocumentId { get; set; }
        public int Attempt { get; set; } = 1;
        public List<TutorPolicy.Mistake>? Mistakes { get; set; }
    }

    public sealed class CheckRequest
    {
        public string? Topic { get; set; }
        public Guid? DocumentId { get; set; }
    }

    public sealed class SubmitRequest
    {
        public Guid QuizId { get; set; }
        public Dictionary<Guid, string>? Answers { get; set; }
        public int TimeTakenSeconds { get; set; }
        public int Attempt { get; set; } = 1;
        /// <summary>Chủ đề đã học trong phiên — không đề nghị lại ở bước "chủ đề tiếp theo".</summary>
        public List<string>? Covered { get; set; }
    }

    public sealed class ReinforceRequest
    {
        public Guid AttemptId { get; set; }
    }

    // ── Trang ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Màn mở đầu. <paramref name="topic"/> + <paramref name="documentId"/> cho phép các trang khác
    /// (sơ đồ tư duy, báo cáo tuần) mở thẳng một phiên về đúng chủ đề — trình duyệt tự bắt đầu.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index(string? topic = null, Guid? documentId = null, CancellationToken ct = default)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _home.HandleAsync(new GetTutorHomeQuery { UserId = userId.Value }, ct);
        ViewBag.PresetTopic = string.IsNullOrWhiteSpace(topic) ? null : topic.Trim();
        ViewBag.PresetDocumentId = documentId;
        ViewBag.Profile = await _remediation.GetProfileAsync(userId.Value, ct);
        return View(result.Data);
    }

    // ── ② Giảng ───────────────────────────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Teach([FromBody] TeachRequest? body, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Chưa đăng nhập" });
        if (body == null || string.IsNullOrWhiteSpace(body.Topic)) return Json(new { success = false, message = "Chọn một chủ đề trước đã." });

        var result = await _teach.HandleAsync(new TutorTeachCommand
        {
            UserId = userId.Value,
            Topic = body.Topic,
            DocumentId = body.DocumentId,
            Attempt = body.Attempt,
            // Trình duyệt gửi lại câu sai của lần kiểm tra trước — giới hạn số lượng ngay ở cửa.
            Mistakes = (body.Mistakes ?? new List<TutorPolicy.Mistake>()).Take(TutorPolicy.MaxMistakes).ToList()
        }, ct);

        if (!result.IsSuccess) return Json(new { success = false, message = result.Message });
        var d = result.Data!;
        return Json(new
        {
            success = true,
            topic = d.Topic,
            attempt = d.Attempt,
            style = d.StyleLabel,
            lesson = d.Lesson,
            onTarget = d.OnTarget,
            sources = d.Sources.Select(s => new { documentId = s.DocumentId, chunkIndex = s.ChunkIndex, title = s.DocumentTitle })
        });
    }

    // ── ③ Kiểm tra ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sinh quiz kiểm tra ngắn bằng ĐÚNG handler của bài luyện nhắm chủ đề, rồi trả câu hỏi (KHÔNG
    /// kèm đáp án) để làm ngay trong trang gia sư. Ghi mốc bắt đầu (QuizStart) như trang làm quiz thường
    /// để thời gian làm bài được tính ở máy chủ.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Check([FromBody] CheckRequest? body, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Chưa đăng nhập" });
        if (body == null || string.IsNullOrWhiteSpace(body.Topic)) return Json(new { success = false, message = "Thiếu chủ đề cần kiểm tra." });

        var tao = await _practice.HandleAsync(new GenerateTargetedPracticeCommand
        {
            UserId = userId.Value,
            Topic = body.Topic,
            AsFlashcards = false,
            DocumentId = body.DocumentId,
            QuestionCount = TutorPolicy.CheckQuestionCount
        }, ct);
        if (!tao.IsSuccess || tao.Data?.QuizId == null) return Json(new { success = false, message = tao.Message });

        var quiz = await Uow.Quizzes.GetWithQuestionsAsync(tao.Data.QuizId.Value, ct);
        if (quiz == null || quiz.UserId != userId.Value) return Json(new { success = false, message = "Không mở được bài kiểm tra vừa tạo." });

        await Uow.QuizStarts.AddAsync(new Zenith.Domain.Entities.QuizStart
        {
            UserId = userId.Value,
            QuizId = quiz.Id,
            StartedAt = DateTime.UtcNow
        }, ct);
        await Uow.SaveChangesAsync(ct);

        return Json(new
        {
            success = true,
            quizId = quiz.Id,
            topic = tao.Data.Topic,
            questions = quiz.Questions.OrderBy(q => q.OrderIndex).Select(q => new
            {
                id = q.Id,
                content = q.Content,
                options = BankRules.ParseOptions(q.OptionsJson)
            })
        });
    }

    // ── ④ Nộp + quyết định ────────────────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit([FromBody] SubmitRequest? body, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Chưa đăng nhập" });
        if (body == null || body.QuizId == Guid.Empty) return Json(new { success = false, message = "Thiếu bài làm." });

        // Nộp qua ĐÚNG handler của trang làm quiz: chấm ở máy chủ, kiểm quyền, cộng XP, ghi nhật ký —
        // và bài làm chảy thẳng vào trang Điểm yếu, báo cáo tuần.
        var nop = await _submit.HandleAsync(new SubmitQuizCommand
        {
            UserId = userId.Value,
            Dto = new SubmitQuizDto
            {
                QuizId = body.QuizId,
                TimeTakenSeconds = Math.Max(1, body.TimeTakenSeconds),
                Answers = body.Answers ?? new Dictionary<Guid, string>()
            }
        }, ct);
        if (!nop.IsSuccess || nop.Data == null) return Json(new { success = false, message = nop.Message });

        var kq = nop.Data;
        var phan = TutorPolicy.Decide(kq.CorrectCount, kq.TotalCount, body.Attempt);

        // Chủ đề kế tiếp: tính lại từ bài làm THẬT (đã gồm bài vừa nộp), bỏ những chủ đề đã học trong phiên.
        var daHoc = new HashSet<string>((body.Covered ?? new List<string>()).Take(50), StringComparer.OrdinalIgnoreCase);
        var tatCa = await Uow.Quizzes.GetAllAttemptsByUserAsync(userId.Value, ct);
        var tiep = GetTutorHomeQueryHandler.CandidatesFrom(tatCa, GetTutorHomeQueryHandler.MaxCandidates)
            .Where(c => !daHoc.Contains(c.Topic))
            .Take(3)
            .Select(c => new { topic = c.Topic, percent = c.Percent, reason = c.Reason });

        return Json(new
        {
            success = true,
            attemptId = kq.AttemptId,
            score = kq.Score,
            correct = kq.CorrectCount,
            total = kq.TotalCount,
            questions = kq.Questions.Select(q => new
            {
                id = q.QuestionId,
                content = q.Content,
                selected = q.SelectedAnswer,
                correctAnswer = q.CorrectAnswer,
                explanation = q.Explanation,
                isCorrect = q.IsCorrect
            }),
            verdict = new
            {
                decision = phan.Decision.ToString(),
                nextAttempt = phan.NextAttempt,
                nextStyle = TutorPolicy.StyleLabel(phan.NextStyle),
                makeFlashcards = phan.MakeFlashcards,
                title = phan.Title,
                message = phan.Message
            },
            nextTopics = tiep
        });
    }

    // ── ⑤ Củng cố ─────────────────────────────────────────────────────────────────────────────

    /// <summary>Biến câu sai của một lượt làm thành thẻ ghi nhớ. Không gọi AI; handler tự kiểm quyền sở hữu lượt làm và chống tạo trùng.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reinforce([FromBody] ReinforceRequest? body, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Chưa đăng nhập" });
        if (body == null || body.AttemptId == Guid.Empty) return Json(new { success = false, message = "Thiếu lượt làm bài." });

        var result = await _mistakeCards.HandleAsync(new CreateFlashcardsFromMistakesCommand
        {
            UserId = userId.Value,
            AttemptId = body.AttemptId
        }, ct);
        return Json(new { success = result.IsSuccess, created = result.IsSuccess ? result.Data : 0, message = result.Message });
    }
}
