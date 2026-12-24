using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Application.Features.Quizzes;              // 🆕 (2026-09-01) AdaptiveQuizEngine
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Application.Features.Quizzes.Queries;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

public class QuizController : ZenithControllerBase
{
    private readonly GetQuizzesQueryHandler     _getAll;
    private readonly GenerateQuizCommandHandler _generate;
    private readonly SubmitQuizCommandHandler   _submit;
    private readonly GetDocumentsQueryHandler   _getDocs;
    private readonly GetQuizAttemptQueryHandler _getAttempt;
    private readonly DeleteQuizCommandHandler   _delete;
    // 🆕 (2026-09-02, đợt 4) Hai vòng lặp mới từ trang Kết quả: làm lại câu sai, và biến câu
    // sai thành flashcard.
    private readonly CreateRetryQuizCommandHandler _retry;
    private readonly CreateFlashcardsFromMistakesCommandHandler _mistakeCards;
    // 🆕 (2026-09-03, đợt 5) Đề thi thử tổng hợp, và xuất đề ra tệp để in.
    private readonly GenerateMockExamCommandHandler _mockExam;
    private readonly Zenith.Application.Features.Export.Queries.ExportQuizQueryHandler _exportQuiz;
    // 🆕 (2026-09-13, đợt 12) "Vì sao mình sai?" trên trang Kết quả.
    private readonly ExplainMistakeCommandHandler _explain;
    private readonly TakeQuizService _take;

    public QuizController(
        ICurrentUserService currentUser,
        IUnitOfWork uow,
        GetQuizzesQueryHandler getAll,
        GenerateQuizCommandHandler generate,
        SubmitQuizCommandHandler submit,
        GetDocumentsQueryHandler getDocs,
        GetQuizAttemptQueryHandler getAttempt,
        DeleteQuizCommandHandler delete,
        CreateRetryQuizCommandHandler retry,
        CreateFlashcardsFromMistakesCommandHandler mistakeCards,
        GenerateMockExamCommandHandler mockExam,
        Zenith.Application.Features.Export.Queries.ExportQuizQueryHandler exportQuiz,
        ExplainMistakeCommandHandler explain,
        TakeQuizService take) : base(currentUser, uow)
    {
        _getAll = getAll; _generate = generate; _submit = submit; _getDocs = getDocs;
        _getAttempt = getAttempt; _delete = delete;
        _retry = retry; _mistakeCards = mistakeCards;
        _mockExam = mockExam; _exportQuiz = exportQuiz; _explain = explain; _take = take;
    }

    /// <summary>
    /// 🆕 (2026-09-13, đợt 12) AI giảng lại MỘT câu người học làm sai (gọi từ trang Kết quả).
    ///
    /// [EnableRateLimiting("ai")] vì nó gọi mô hình — cùng nhóm hạn mức với sinh quiz/flashcard.
    /// POST + antiforgery: mỗi lần bấm là một lượt gọi tốn tiền, không để trang khác gọi hộ.
    /// Trả JSON để trang Kết quả chèn lời giảng ngay dưới câu đó, không phải tải lại cả trang
    /// (tải lại sẽ cuộn về đầu, người học mất chỗ đang đọc trong một bài 30 câu).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Explain(Guid attemptId, Guid questionId, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();

        var kq = await _explain.HandleAsync(new ExplainMistakeCommand
        {
            AttemptId = attemptId, QuestionId = questionId, UserId = userId
        }, ct);

        return kq.IsSuccess
            ? Json(new { ok = true, text = kq.Data })
            : Json(new { ok = false, error = kq.Message });
    }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Tạo ĐỀ THI THỬ tổng hợp rồi vào làm ngay.
    ///
    /// POST + antiforgery vì nó ghi cơ sở dữ liệu. KHÔNG gắn [EnableRateLimiting("ai")]: lệnh
    /// này CỐ Ý không gọi mô hình nào (xem GenerateMockExamCommand), nên xếp nó chung nhóm
    /// hạn mức với các đường gọi AI là chặn nhầm một thao tác rẻ.
    /// </summary>
    // 🆕 (2026-12-24, đợt 61) Mục phụ: ẩn khi Features:Extras tắt (404 — FeatureGateMiddleware).
    [Zenith.Web.Helpers.ExtraFeature]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MockExam(int questionCount = MockExamRules.DefaultQuestions, Guid? documentId = null)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _mockExam.HandleAsync(new GenerateMockExamCommand
        {
            UserId        = userId.Value,
            QuestionCount = questionCount,
            DocumentId    = documentId
        });

        if (!result.IsSuccess)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Index");
        }

        TempData["Success"] = result.Message;
        return RedirectToAction("Take", new { id = result.Data });
    }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Tải đề về dạng Markdown để in hoặc chép sang Word.
    ///
    /// GET chứ không POST: đây là thao tác CHỈ ĐỌC, không ghi gì và không tốn hạn mức API —
    /// đúng ngữ nghĩa của GET, và nhờ vậy người dùng lưu được liên kết hoặc mở tab mới.
    /// Việc kiểm quyền sở hữu nằm trong handler.
    /// </summary>
    // 🆕 (2026-12-24, đợt 61) Mục phụ: ẩn khi Features:Extras tắt (404 — FeatureGateMiddleware).
    [Zenith.Web.Helpers.ExtraFeature]
    public async Task<IActionResult> Export(Guid id)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _exportQuiz.HandleAsync(
            new Zenith.Application.Features.Export.Queries.ExportQuizQuery
            {
                UserId = userId.Value,
                QuizId = id
            });

        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Index");
        }

        // Encoding.UTF8 tường minh: File(string, ...) mặc định dùng UTF-8 KHÔNG có BOM, và
        // khi đó Word trên Windows mở tệp bằng bảng mã hệ thống ⇒ toàn bộ tiếng Việt có dấu
        // thành ký tự rác. Thêm BOM là cách duy nhất chắc chắn để Word nhận đúng UTF-8.
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(System.Text.Encoding.UTF8.GetBytes(result.Data.Content))
            .ToArray();

        return File(bytes, result.Data.ContentType, result.Data.FileName);
    }

    // 🔧 (2026-12-13, đợt 54) Nhận công tắc nhóm chức năng qua [FromServices] (chỉ action này cần, không nới constructor).
    public async Task<IActionResult> Index([FromServices] Zenith.Application.Common.FeatureFlags tinhNang)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var result = await _getAll.HandleAsync(new GetQuizzesQuery { UserId = userId.Value });
        var dsQuiz = result.Data ?? new List<QuizDto>();

        // Nhóm game tắt ⇒ bỏ các bài "🎯 Thử thách ngày dd/MM" khỏi danh sách. Job sinh thử thách đã chạy mỗi sáng từ đợt 33,
        // nên tài khoản dùng lâu (kể cả tài khoản demo) có hàng chục bài như vậy chen giữa quiz thật — đúng thứ vừa ẩn ở
        // mọi chỗ khác. Chỉ ẩn khỏi DANH SÁCH: bài và lượt làm vẫn còn, phân tích điểm yếu vẫn tính, mở bằng đường dẫn vẫn được.
        // 🔧 (đợt 54.1) Dùng luật chung DailyChallengeRules.HiddenFromLists — cùng luật với chuông, ô tìm kiếm, bộ chọn và bộ đếm.
        dsQuiz = dsQuiz.Where(q => !DailyChallengeRules.HiddenFromLists(tinhNang.Gamification, q.Title)).ToList();

        return View(dsQuiz);
    }

    public async Task<IActionResult> Create(Guid? documentId)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var docs = await _getDocs.HandleAsync(new GetDocumentsQuery { UserId = userId.Value });
        ViewBag.Documents = docs.Data ?? new List<Zenith.Application.Common.DTOs.Document.DocumentDto>();
        return View(new GenerateQuizDto { DocumentId = documentId ?? Guid.Empty });
    }

    [HttpPost]
    [EnableRateLimiting("ai")]   // 🆕 (2026-08-29) NF-S-05
    // 🔧 (2026-09-03) [ValidateAntiForgeryToken] — chống CSRF.
    // View đã phát token (tag helper form tự chèn) nhưng máy chủ KHÔNG kiểm thì token đó vô
    // nghĩa: một trang bất kỳ có thể dựng form POST tới đây và trình duyệt vẫn gửi kèm
    // cookie đăng nhập. Các action ghi khác (Next, Retry, MistakeCards, Profile.Update,
    // Document.Read/SelectionCards) đều đã kiểm — đây là những chỗ còn sót.
    [ValidateAntiForgeryToken]
    // 🔧 (2026-09-18) NHẬN CancellationToken. Thiếu nó thì handler chạy với CancellationToken.None:
    // người dùng đóng tab, còn máy chủ vẫn giữ luồng và vẫn thử lại 3 lần với OpenRouter (tối đa
    // ~3 phút và 3 lượt gọi CÓ TÍNH TIỀN) cho một câu trả lời không ai còn đợi.
    public async Task<IActionResult> Generate(GenerateQuizDto dto, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var result = await _generate.HandleAsync(new GenerateQuizCommand { UserId = userId.Value, Dto = dto }, ct);
        if (!result.IsSuccess) { TempData["Error"] = result.Message; return RedirectToAction("Create"); }
        return RedirectToAction("Take", new { id = result.Data!.Id });
    }

    /// <summary>
    /// Trang làm bài. 🔧 (2026-11-23, đợt 43) Chọn câu, kẹp chỉ số câu, mốc giờ máy chủ… dời vào TakeQuizService;
    /// view nhận TakeQuizPage (DTO không có đáp án đúng) thay cho entity Quiz/Question.
    /// </summary>
    public async Task<IActionResult> Take(Guid id, int q = 0, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var kq = await _take.OpenAsync(userId, id, q, ct);
        if (!kq.IsSuccess || kq.Data == null) { TempData["Error"] = kq.Message; return RedirectToAction("Index"); }
        return View(kq.Data);
    }

    /// <summary>
    /// Câu tiếp theo của bài THÍCH ỨNG — POST vì máy chủ phải tự chấm các câu đã làm (xem TakeQuizService.NextAsync).
    /// 🔧 (2026-11-25, đợt 45) Nhận đáp án của MỘT câu (questionId + answer) thay cho cả danh sách answersJson: danh sách
    /// đó do trình duyệt giữ nên sửa được đáp án cũ — đúng cách dò đáp án mà đợt 45 chặn (xem AdaptiveProgress).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Next(Guid quizId, Guid questionId, string? answer, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var kq = await _take.NextAsync(userId, quizId, questionId, answer, ct);
        if (!kq.IsSuccess) { TempData["Error"] = kq.Message; return RedirectToAction("Index"); }
        // Không có lượt nào đang mở (đã nộp, hết hạn) ⇒ quay về trang Take, nó tự quyết định làm tiếp hay bắt đầu mới.
        return kq.Data == null ? RedirectToAction("Take", new { id = quizId }) : View("Take", kq.Data);
    }

    [HttpPost]
    // 🔧 (2026-09-03) [ValidateAntiForgeryToken] — chống CSRF.
    // View đã phát token (tag helper form tự chèn) nhưng máy chủ KHÔNG kiểm thì token đó vô
    // nghĩa: một trang bất kỳ có thể dựng form POST tới đây và trình duyệt vẫn gửi kèm
    // cookie đăng nhập. Các action ghi khác (Next, Retry, MistakeCards, Profile.Update,
    // Document.Read/SelectionCards) đều đã kiểm — đây là những chỗ còn sót.
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(SubmitQuizDto dto)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var result = await _submit.HandleAsync(new SubmitQuizCommand { UserId = userId.Value, Dto = dto });
        if (!result.IsSuccess) { TempData["Error"] = result.Message; return RedirectToAction("Index"); }

        // 🆕 (2026-08-29) F-LH-13: Submit chuyển hướng sang Result, mà Result dựng LẠI DTO từ DB
        // (GetQuizAttemptQuery) nên 2 cờ thử thách tính lúc chấm bài sẽ mất trắng. Gửi kèm qua
        // TempData — đúng cơ chế MVC dành cho thông điệp dùng một lần khi redirect.
        if (result.Data!.IsDailyChallenge) TempData["IsDailyChallenge"] = true;
        if (result.Data!.DoubleXpAwarded)  TempData["DoubleXpAwarded"] = true;
        // 🔧 (2026-09-11) Lượt làm lại không có XP — báo để người học không tưởng là lỗi.
        if (result.Data!.IsRepeatAttempt)  TempData["RepeatAttempt"] = true;
        // 🆕 (2026-11-25, đợt 45) Bài "Làm lại câu sai" cũng không có XP (kể cả lượt đầu) — báo riêng, vì câu "lượt làm
        // lại" ở trên sẽ sai với người vừa làm bài này lần đầu.
        if (result.Data!.IsRetryQuiz)      TempData["RetryQuiz"] = true;

        // 🆕 (2026-09-03, đợt 5) Nhận xét sau bài thi thử — cùng lý do TempData như hai cờ
        // trên: nó dựa vào việc bài có HẾT GIỜ hay không, mà thông tin đó chỉ tồn tại tại
        // thời điểm nộp và không được lưu xuống cơ sở dữ liệu.
        if (!string.IsNullOrEmpty(result.Data!.MockExamVerdict))
            TempData["MockExamVerdict"] = result.Data!.MockExamVerdict;

        // 🆕 (2026-09-18, đợt 15) Chẩn đoán theo nhịp làm bài — cùng đường đi với nhận xét thi
        // thử: chỉ có ý nghĩa cho LƯỢT VỪA NỘP (cần thời gian từng câu của chính lượt đó), nên
        // đi qua TempData chứ không lưu xuống cơ sở dữ liệu.
        if (!string.IsNullOrEmpty(result.Data!.PaceVerdict))
            TempData["PaceVerdict"] = result.Data!.PaceVerdict;

        return RedirectToAction("Result", new { attemptId = result.Data!.AttemptId });
    }

    // 🔧 (2026-08-25) Trước đây action này bỏ trống — view Result.cshtml (@model QuizResultDto)
    // sẽ lỗi ngay khi render. Giờ gọi GetQuizAttemptQueryHandler dựng lại kết quả từ DB.
    public async Task<IActionResult> Result(Guid attemptId)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _getAttempt.HandleAsync(new GetQuizAttemptQuery { AttemptId = attemptId, UserId = userId.Value });
        if (!result.IsSuccess || result.Data == null) { TempData["Error"] = result.Message; return RedirectToAction("Index"); }

        return View(result.Data);
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Tạo một bài mới CHỈ gồm những câu vừa làm sai.
    ///
    /// POST + antiforgery vì nó ghi vào DB. Xem CreateRetryQuizCommandHandler để biết vì sao
    /// tạo bài mới chứ không mở lại bài cũ ở chế độ lọc.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Retry(Guid attemptId)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _retry.HandleAsync(new CreateRetryQuizCommand
        {
            UserId    = userId.Value,
            AttemptId = attemptId
        });

        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Result", new { attemptId });
        }

        TempData["Success"] = result.Message;
        return RedirectToAction("Take", new { id = result.Data.Id });
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Biến những câu vừa làm sai thành flashcard đến hạn ôn ngay.
    /// Xem MistakeFlashcards để biết vì sao đây là một cú bấm chứ không phải hành vi tự động.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MistakeCards(Guid attemptId)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _mistakeCards.HandleAsync(new CreateFlashcardsFromMistakesCommand
        {
            UserId    = userId.Value,
            AttemptId = attemptId
        });

        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;

        // Tạo được thẻ thì đưa thẳng vào phiên ôn — nếu chỉ báo "đã tạo 5 thẻ" rồi để người
        // học ở lại trang Kết quả thì phần lớn sẽ không bao giờ mở tới trang Flashcard.
        return result.IsSuccess && result.Data > 0
            ? RedirectToAction("Review", "Flashcard")
            : RedirectToAction("Result", new { attemptId });
    }

    // 🔧 (2026-08-25) FIX BUG: Quiz/Index.cshtml đã có form 🗑 Xóa gọi asp-action="Delete" từ
    // trước, nhưng action này chưa từng tồn tại → mọi click 404. Thêm action thật, theo đúng
    // pattern DocumentController.Delete.
    [HttpPost]
    // 🔧 (2026-09-03) [ValidateAntiForgeryToken] — chống CSRF.
    // View đã phát token (tag helper form tự chèn) nhưng máy chủ KHÔNG kiểm thì token đó vô
    // nghĩa: một trang bất kỳ có thể dựng form POST tới đây và trình duyệt vẫn gửi kèm
    // cookie đăng nhập. Các action ghi khác (Next, Retry, MistakeCards, Profile.Update,
    // Document.Read/SelectionCards) đều đã kiểm — đây là những chỗ còn sót.
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _delete.HandleAsync(new Zenith.Application.Features.Quizzes.Commands.DeleteQuizCommand { QuizId = id, UserId = userId.Value });
        TempData[result.IsSuccess ? "Success" : "Error"] = result.IsSuccess ? result.Data : result.Message;
        return RedirectToAction("Index");
    }
}
