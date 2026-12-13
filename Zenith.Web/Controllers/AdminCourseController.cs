using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Domain.Interfaces.Repositories;   // 🆕 (đợt 45) CourseCatalogCounts
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Admin soạn KHOÁ HỌC.
///
/// ━━ LUỒNG LÀM VIỆC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// 1. Admin upload tài liệu mẫu qua trang Tài liệu như mọi người (cùng đường cắt đoạn → Qdrant).
/// 2. Ở trang khoá, "Gắn" tài liệu đó vào khoá ⇒ sinh viên ghi danh là đọc/hỏi AI được ngay.
/// 3. "Sinh quiz bằng AI" dẫn sang trang tạo quiz sẵn có; xong thì gắn quiz vào khoá — quiz vào
///    ở trạng thái CHƯA DUYỆT. Admin mở trang Duyệt, sửa/xoá từng câu, rồi bấm Phát hành.
///
/// Không viết đường sinh quiz thứ hai cho khoá học: đường cũ đã xử lý hạn mức AI, câu hỏi dư
/// cho chế độ thích ứng, chủ đề cho phân tích điểm yếu… — nhân đôi là để hai bên lệch nhau.
/// </summary>
[Route("admin/course")]
public class AdminCourseController : AdminControllerBase
{
    public AdminCourseController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    private Guid Me => CurrentUser.UserId!.Value;   // AdminControllerBase đã chắc chắn có người dùng

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var courses = (await Uow.Courses.GetAllAsync(ct)).OrderByDescending(c => c.CreatedAt).ToList();
        // 🔧 (2026-11-25, đợt 45) Đếm trong SQL — cùng lý do với CourseController.Index (không tải cả bảng Enrollments
        // và các cột JSON lớn của tài liệu chỉ để đếm).
        var soLieu = await Uow.Courses.GetCatalogCountsAsync(ct);
        var quizzes = await Uow.Quizzes.FindAsync(q => q.CourseId != null && q.IsActive, ct);
        var rows = courses.Select(c =>
        {
            var so = soLieu.TryGetValue(c.Id, out var x) ? x : new CourseCatalogCounts(0, 0);
            return new CourseCardVm(c.Id, c.Title, c.Description, c.IsPublished,
                so.Documents, quizzes.Count(q => q.CourseId == c.Id && q.IsPublished),
                quizzes.Count(q => q.CourseId == c.Id && !q.IsPublished), so.Students, false);
        }).ToList();
        return View("~/Views/AdminCourse/Index.cshtml", rows);
    }

    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? title, string? description, CancellationToken ct)
    {
        var loi = CourseRules.Validate(title, description);
        if (loi.Count > 0) { TempData["Error"] = string.Join(" ", loi); return RedirectToAction(nameof(Index)); }
        var c = new Course { Title = title!.Trim(), Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(), CreatedByUserId = Me };
        await Uow.Courses.AddAsync(c, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = "Đã tạo khoá học (bản nháp). Gắn tài liệu, quiz rồi bấm Mở khoá học.";
        return RedirectToAction(nameof(Manage), new { id = c.Id });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Manage(Guid id, [FromServices] Zenith.Application.Common.FeatureFlags tinhNang, CancellationToken ct)
    {
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        if (c == null) return NotFound();

        var docsTrongKhoa = (await Uow.Documents.FindAsync(d => d.CourseId == id, ct)).ToList();
        var quizTrongKhoa = (await Uow.Quizzes.FindAsync(q => q.CourseId == id && q.IsActive, ct)).OrderBy(q => q.CreatedAt).ToList();
        // Chỉ gắn được đồ CỦA CHÍNH Admin này và chưa thuộc khoá nào: gắn tài liệu của sinh viên
        // là công khai đồ cá nhân của họ; gắn một món vào hai khoá thì gỡ ở khoá này mất ở khoá kia.
        var docsCuaToi = (await Uow.Documents.GetByUserIdAsync(Me, ct)).Where(d => d.CourseId == null && d.Status == DocumentStatus.Ready).ToList();
        // 🔧 (2026-12-13, đợt 54.1) Tắt nhóm game ⇒ bài thử thách của chính Admin không nằm trong danh sách "gắn vào khoá".
        var quizCuaToi = (await Uow.Quizzes.GetByUserIdAsync(Me, ct))
            .Where(q => q.CourseId == null && !q.IsMockExam
                     && !Zenith.Application.Features.Quizzes.DailyChallengeRules.HiddenFromLists(tinhNang.Gamification, q.Title)).ToList();
        var enr = await Uow.Enrollments.FindAsync(e => e.CourseId == id, ct);
        var ids = enr.Select(e => e.UserId).Distinct().ToList();
        var hocVien = (await Uow.Users.FindAsync(u => ids.Contains(u.Id), ct)).OrderBy(u => u.FullName).ToList();

        return View("~/Views/AdminCourse/Manage.cshtml", new CourseManageVm
        {
            Course = CourseInfo.From(c),
            Documents = docsTrongKhoa.Select(CourseDocumentInfo.From).ToList(),
            Quizzes = quizTrongKhoa.Select(CourseQuizInfo.From).ToList(),
            MyFreeDocuments = docsCuaToi.Select(CourseDocumentInfo.From).ToList(),
            MyFreeQuizzes = quizCuaToi.Select(CourseQuizInfo.From).ToList(),
            Students = hocVien.Select(CourseStudentInfo.From).ToList()
        });
    }

    [HttpPost("{id:guid}/update")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(Guid id, string? title, string? description, CancellationToken ct)
    {
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        if (c == null) return NotFound();
        var loi = CourseRules.Validate(title, description);
        if (loi.Count > 0) { TempData["Error"] = string.Join(" ", loi); return RedirectToAction(nameof(Manage), new { id }); }
        c.Title = title!.Trim();
        c.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = "Đã lưu thông tin khoá học.";
        return RedirectToAction(nameof(Manage), new { id });
    }

    [HttpPost("{id:guid}/publish")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid id, bool publish, CancellationToken ct)
    {
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        if (c == null) return NotFound();
        c.IsPublished = publish;
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = publish ? "Khoá học đã mở — sinh viên thấy trong danh mục Khoá học." : "Đã đóng khoá học. Sinh viên đã ghi danh tạm thời không vào được.";
        return RedirectToAction(nameof(Manage), new { id });
    }

    /// <summary>
    /// Xoá khoá: gỡ CourseId khỏi tài liệu/quiz TRƯỚC (không có khoá ngoại nên cơ sở dữ liệu không
    /// tự làm), để chúng quay về làm đồ cá nhân của Admin chứ không mất. Ghi danh tự xoá theo CASCADE.
    /// </summary>
    [HttpPost("{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        if (c == null) return NotFound();
        foreach (var d in await Uow.Documents.FindAsync(d => d.CourseId == id, ct)) { d.CourseId = null; await Uow.Documents.UpdateAsync(d, ct); }
        foreach (var q in await Uow.Quizzes.FindAsync(q => q.CourseId == id, ct)) { q.CourseId = null; q.IsPublished = false; await Uow.Quizzes.UpdateAsync(q, ct); }
        await Uow.Courses.DeleteAsync(c, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã xoá khoá \"{c.Title}\". Tài liệu và quiz vẫn còn trong kho của bạn.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/doc")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AttachDocument(Guid id, Guid documentId, bool attach, CancellationToken ct)
    {
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        var d = await Uow.Documents.GetByIdAsync(documentId, ct);
        if (c == null || d == null) return NotFound();
        if (attach)
        {
            if (d.UserId != Me || d.CourseId != null || d.Status != DocumentStatus.Ready) { TempData["Error"] = "Chỉ gắn được tài liệu của chính bạn, đã xử lý xong và chưa thuộc khoá nào."; return RedirectToAction(nameof(Manage), new { id }); }
            d.CourseId = id;
        }
        else if (d.CourseId == id) d.CourseId = null;
        await Uow.Documents.UpdateAsync(d, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = attach ? $"Đã gắn \"{d.Title}\" vào khoá." : $"Đã gỡ \"{d.Title}\" khỏi khoá.";
        return RedirectToAction(nameof(Manage), new { id });
    }

    [HttpPost("{id:guid}/quiz")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AttachQuiz(Guid id, Guid quizId, string op, CancellationToken ct)
    {
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        var q = await Uow.Quizzes.GetByIdAsync(quizId, ct);
        if (c == null || q == null) return NotFound();
        switch (op)
        {
            case "attach":
                if (q.UserId != Me || q.CourseId != null) { TempData["Error"] = "Chỉ gắn được quiz của chính bạn và chưa thuộc khoá nào."; return RedirectToAction(nameof(Manage), new { id }); }
                // Luôn vào ở trạng thái CHƯA DUYỆT, kể cả khi Admin tin quiz đã đúng: bước duyệt là
                // lúc duy nhất có người thật đọc câu hỏi AI sinh ra trước khi sinh viên bị chấm theo nó.
                q.CourseId = id; q.IsPublished = false;
                TempData["Success"] = $"Đã gắn \"{q.Title}\". Hãy bấm Duyệt để kiểm từng câu rồi phát hành.";
                break;
            case "publish":
            case "unpublish":
                if (q.CourseId != id) return NotFound();
                q.IsPublished = op == "publish";
                TempData["Success"] = q.IsPublished ? $"Đã phát hành \"{q.Title}\" cho sinh viên." : $"Đã thu hồi \"{q.Title}\" về bản nháp.";
                break;
            case "detach":
                if (q.CourseId != id) return NotFound();
                q.CourseId = null; q.IsPublished = false;
                TempData["Success"] = $"Đã gỡ \"{q.Title}\" khỏi khoá.";
                break;
            default: return BadRequest();
        }
        await Uow.Quizzes.UpdateAsync(q, ct);
        await Uow.SaveChangesAsync(ct);
        return (op == "publish" || op == "unpublish") && Request.Form["from"] == "review"
            ? RedirectToAction(nameof(Review), new { quizId })
            : RedirectToAction(nameof(Manage), new { id });
    }

    /// <summary>
    /// 🆕 (2026-09-13, đợt 12) Dựng ĐỀ THI CUỐI KHOÁ từ mọi quiz ĐÃ DUYỆT của khoá.
    ///
    /// Chỉ lấy câu từ quiz đã phát hành: câu trong bản nháp chưa ai đọc lại, mà đây là bài
    /// tính điểm tổng kết — sai một đáp án ở đây đắt hơn nhiều so với ở một quiz ôn tập.
    /// Phần chọn câu dùng lại MockExamRules (phủ đều chủ đề, cân độ khó, xáo trộn) thay vì
    /// viết phép chọn thứ hai; nhân bản câu hỏi chứ không tham chiếu, cùng lý do đã ghi ở
    /// GenerateMockExamCommand: sửa/xoá quiz gốc sau này không được phép làm hỏng bài thi.
    ///
    /// Đề tạo ra ở trạng thái CHƯA PHÁT HÀNH — Admin vẫn phải mở trang Duyệt xem qua rồi mới
    /// phát hành, đúng luật đã đặt cho mọi quiz của khoá.
    /// </summary>
    [HttpPost("{id:guid}/final-exam")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateFinalExam(Guid id, int questionCount, CancellationToken ct)
    {
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        if (c == null) return NotFound();

        var daDuyet = (await Uow.Quizzes.FindAsync(q => q.CourseId == id && q.IsActive && q.IsPublished && !q.IsMockExam, ct)).ToList();
        var kho = new List<Zenith.Domain.Entities.Question>();
        foreach (var q in daDuyet)
        {
            var full = await Uow.Quizzes.GetWithQuestionsAsync(q.Id, ct);
            if (full != null) kho.AddRange(full.Questions);
        }

        if (kho.Count < Zenith.Application.Features.Quizzes.MockExamRules.MinQuestions)
        {
            TempData["Error"] = $"Cần ít nhất {Zenith.Application.Features.Quizzes.MockExamRules.MinQuestions} câu trong các quiz ĐÃ PHÁT HÀNH của khoá — hiện mới có {kho.Count}.";
            return RedirectToAction(nameof(Manage), new { id });
        }

        var soCau = questionCount > 0 ? questionCount : CourseExamRules.DefaultQuestions;
        var chon = Zenith.Application.Features.Quizzes.MockExamRules.PickQuestions(kho, soCau, Random.Shared);
        if (chon.Count == 0) { TempData["Error"] = "Không chọn được câu hỏi nào cho đề thi."; return RedirectToAction(nameof(Manage), new { id }); }

        var de = new Zenith.Domain.Entities.Quiz
        {
            UserId = Me,
            CourseId = id,
            Title = CourseExamRules.BuildTitle(c.Title, Zenith.Application.Common.VietnamTime.Now),
            TotalQuestions = chon.Count,
            IsActive = true,
            IsMockExam = true,
            IsPublished = false,
            TimeLimitSeconds = Zenith.Application.Features.Quizzes.MockExamRules.TimeLimitFor(chon.Count)
        };
        foreach (var src in chon)
        {
            de.Questions.Add(new Zenith.Domain.Entities.Question
            {
                QuizId = de.Id,
                Type = src.Type,
                Content = src.Content,
                OptionsJson = src.OptionsJson,
                CorrectAnswer = src.CorrectAnswer,
                Explanation = src.Explanation,
                Topic = src.Topic,
                DifficultyLevel = src.DifficultyLevel,
                OrderIndex = de.Questions.Count,
                // 🆕 (2026-11-30, đợt 46) Đề lớp dựng từ quiz đã phát hành ⇒ học viên đã làm quiz đó sẽ gặp LẠI câu này.
                // Trỏ về câu gốc để phân tích điểm yếu tính đây là lần gặp lại, không phải bằng chứng hiểu biết mới.
                SourceQuestionId = src.SourceQuestionId ?? src.Id,
                DistractorNotesJson = src.DistractorNotesJson,
                CalibratedDifficulty = src.CalibratedDifficulty,
                CalibrationSampleSize = src.CalibrationSampleSize,
                CalibratedAt = src.CalibratedAt,
                CognitiveLevel = src.CognitiveLevel
            });
        }

        await Uow.Quizzes.AddAsync(de, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã dựng đề {chon.Count} câu từ {daDuyet.Count} quiz đã phát hành. Hãy duyệt rồi phát hành.";
        return RedirectToAction(nameof(Review), new { quizId = de.Id });
    }

    // ── Duyệt quiz ───────────────────────────────────────────────────────────────────────────

    [HttpGet("quiz/{quizId:guid}/review")]
    public async Task<IActionResult> Review(Guid quizId, CancellationToken ct)
    {
        var q = await Uow.Quizzes.GetWithQuestionsAsync(quizId, ct);
        if (q == null || q.CourseId is not Guid cid) return NotFound();
        var c = await Uow.Courses.GetByIdAsync(cid, ct);
        if (c == null) return NotFound();
        return View("~/Views/AdminCourse/Review.cshtml", QuizReviewPage.From(q, c));
    }

    [HttpPost("quiz/{quizId:guid}/question/{questionId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveQuestion(Guid quizId, Guid questionId, string? content, string? options, string? correctAnswer, string? explanation, string? topic, int difficulty, CancellationToken ct)
    {
        var q = await Uow.Questions.GetByIdAsync(questionId, ct);
        if (q == null || q.QuizId != quizId) return NotFound();
        var quiz = await Uow.Quizzes.GetByIdAsync(quizId, ct);
        if (quiz == null || quiz.CourseId == null) return NotFound();
        // Quiz ĐANG PHÁT HÀNH thì không cho sửa: sinh viên có thể đang làm dở, và trang kết quả cũ
        // chấm lại theo đáp án mới ⇒ điểm trong lịch sử tự đổi. Thu hồi về nháp rồi sửa là hành
        // động có chủ ý, Admin biết mình đang làm gì.
        if (quiz.IsPublished) { TempData["Error"] = "Quiz đang phát hành — hãy Thu hồi về nháp trước khi sửa câu hỏi."; return RedirectToAction(nameof(Review), new { quizId }); }

        var ds = QuizReviewRules.ParseOptions(options);
        var loi = QuizReviewRules.Validate(q.Type, content, ds, correctAnswer, topic);
        if (loi.Count > 0) { TempData["Error"] = $"Câu {q.OrderIndex + 1}: " + string.Join(" ", loi); return Redirect($"/admin/course/quiz/{quizId}/review#q-{questionId}"); }

        q.Content = content!.Trim();
        if (q.Type != QuestionType.FillInBlank) q.OptionsJson = QuizReviewRules.OptionsToJson(ds);
        q.CorrectAnswer = correctAnswer!.Trim();
        q.Explanation = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim();
        q.Topic = topic!.Trim();
        q.DifficultyLevel = Math.Clamp(difficulty, 1, 3);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu câu {q.OrderIndex + 1}.";
        return Redirect($"/admin/course/quiz/{quizId}/review#q-{questionId}");
    }

    [HttpPost("quiz/{quizId:guid}/question/{questionId:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteQuestion(Guid quizId, Guid questionId, CancellationToken ct)
    {
        var q = await Uow.Questions.GetByIdAsync(questionId, ct);
        var quiz = await Uow.Quizzes.GetByIdAsync(quizId, ct);
        if (q == null || quiz == null || q.QuizId != quizId || quiz.CourseId == null) return NotFound();
        if (quiz.IsPublished) { TempData["Error"] = "Quiz đang phát hành — hãy Thu hồi về nháp trước khi xoá câu hỏi."; return RedirectToAction(nameof(Review), new { quizId }); }
        var conLai = await Uow.Questions.CountAsync(x => x.QuizId == quizId, ct);
        if (conLai <= 1) { TempData["Error"] = "Quiz phải còn ít nhất một câu — muốn bỏ hẳn thì gỡ quiz khỏi khoá."; return RedirectToAction(nameof(Review), new { quizId }); }

        await Uow.Questions.DeleteAsync(q, ct);
        // TotalQuestions phải giảm theo — trang làm bài và điểm số chia theo con số này.
        // AdaptiveLength cũng không được lớn hơn số câu còn lại.
        quiz.TotalQuestions = conLai - 1;
        if (quiz.AdaptiveLength > quiz.TotalQuestions) quiz.AdaptiveLength = quiz.TotalQuestions;
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = "Đã xoá câu hỏi.";
        return RedirectToAction(nameof(Review), new { quizId });
    }
}
