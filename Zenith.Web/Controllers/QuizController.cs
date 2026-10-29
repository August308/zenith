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
    private readonly GetQuizDetailQueryHandler  _getDetail;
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

    public QuizController(
        ICurrentUserService currentUser,
        IUnitOfWork uow,
        GetQuizzesQueryHandler getAll,
        GenerateQuizCommandHandler generate,
        SubmitQuizCommandHandler submit,
        GetDocumentsQueryHandler getDocs,
        GetQuizDetailQueryHandler getDetail,
        GetQuizAttemptQueryHandler getAttempt,
        DeleteQuizCommandHandler delete,
        CreateRetryQuizCommandHandler retry,
        CreateFlashcardsFromMistakesCommandHandler mistakeCards,
        GenerateMockExamCommandHandler mockExam,
        Zenith.Application.Features.Export.Queries.ExportQuizQueryHandler exportQuiz,
        ExplainMistakeCommandHandler explain) : base(currentUser, uow)
    {
        _getAll = getAll; _generate = generate; _submit = submit; _getDocs = getDocs;
        _getDetail = getDetail; _getAttempt = getAttempt; _delete = delete;
        _retry = retry; _mistakeCards = mistakeCards;
        _mockExam = mockExam; _exportQuiz = exportQuiz; _explain = explain;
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

    public async Task<IActionResult> Index()
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var result = await _getAll.HandleAsync(new GetQuizzesQuery { UserId = userId.Value });
        return View(result.Data ?? new List<QuizDto>());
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

    // 🔧 (2026-08-25) Trước đây action này bỏ trống, không load Quiz/Question nào — view
    // Take.cshtml (@model (Quiz, Question, int, int)) sẽ NullReferenceException ngay khi render.
    // Giờ gọi GetQuizDetailQueryHandler lấy quiz+questions thật, chọn câu theo query "q", và
    // tự kẹp (clamp) chỉ số câu hỏi trong khoảng hợp lệ để tránh lỗi khi user sửa URL tay.
    public async Task<IActionResult> Take(Guid id, int q = 0)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _getDetail.HandleAsync(new GetQuizDetailQuery { QuizId = id, UserId = userId.Value });
        if (!result.IsSuccess || result.Data == null) { TempData["Error"] = result.Message; return RedirectToAction("Index"); }

        var quiz = result.Data;
        var questions = quiz.Questions.OrderBy(x => x.OrderIndex).ToList();
        if (questions.Count == 0) { TempData["Error"] = "Bài quiz chưa có câu hỏi nào"; return RedirectToAction("Index"); }

        // 🆕 (2026-09-01) Bài THÍCH ỨNG bắt đầu bằng một câu ở mức trung bình do
        // AdaptiveQuizEngine chọn, không phải câu OrderIndex = 0. Từ câu thứ hai trở đi thì
        // đi qua action Next (POST) vì máy chủ cần biết đã trả lời đúng/sai những gì.
        if (quiz.IsAdaptive)
        {
            // 🔧 (2026-09-04, đợt 6) Đi qua PickNextSmart thay vì gọi thẳng PickNext.
            //
            // Câu ĐẦU TIÊN cũng phải theo cùng một luật với các câu sau. Trước đây chỗ này cố
            // định StartLevel còn action Next thì tính bậc thang — hai đường mã khác nhau cho
            // cùng một quyết định, đúng kiểu cặp đôi sẽ lệch nhau ở lần sửa tiếp theo.
            //
            // ⚠️ ĐÂY LÀ THAY ĐỔI HÀNH VI, không phải chỉ dọn mã: với kho đã hiệu chuẩn, câu
            // mở đầu nay là câu có độ khó logit GẦN 0 NHẤT, chứ không còn là câu bậc-2 có
            // OrderIndex nhỏ nhất. Cả hai đều nghĩa là "bắt đầu ở mức trung bình", nhưng bản
            // mới chọn theo con số đo được thay vì theo nhãn AI — đó chính là điều mong muốn.
            var (first, ability, usedIrt) = AdaptiveQuizEngine.PickNextSmart(
                questions, Array.Empty<Guid>(), Array.Empty<AbilityEstimator.Response>());
            if (first == null) { TempData["Error"] = "Bài quiz chưa có câu hỏi nào"; return RedirectToAction("Index"); }

            // Mở /quiz/take của bài thích ứng luôn là CÂU ĐẦU (các câu sau đi qua action Next).
            var moHinhDau = BuildTakeModel(quiz, first, answeredCount: 0, answersJson: "{}", ability, usedIrt);
            await GanDongHoAsync(moHinhDau, userId.Value, laCauDau: true);
            return View(moHinhDau);
        }

        var index = Math.Clamp(q, 0, questions.Count - 1);
        var moHinh = new TakeQuizViewModel
        {
            Quiz = quiz,
            Question = questions[index],
            QuestionIndex = index,
            TotalQuestions = questions.Count,
            IsAdaptive = false,
            DifficultyLevel = questions[index].DifficultyLevel,
            IsLastQuestion = index >= questions.Count - 1
        };
        await GanDongHoAsync(moHinh, userId.Value, laCauDau: index == 0);
        return View(moHinh);
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Mở (hoặc dùng tiếp) MỐC BẮT ĐẦU ở máy chủ cho lượt làm bài, rồi gắn
    /// khoảng thời gian đã trôi vào mô hình để trình duyệt dựng đồng hồ. Quyết định "dùng tiếp
    /// hay bắt đầu mới" nằm ở ExamClock.OnOpen (hàm thuần, có test); ở đây chỉ đọc/ghi bảng.
    ///
    /// Action GET mà GHI cơ sở dữ liệu là có chủ ý: mốc bắt đầu chỉ có nghĩa khi được ghi đúng
    /// lúc đề hiện ra. Ghi lặp lại vô hại — mở lại trang trong lúc lượt còn hạn thì dùng tiếp
    /// mốc cũ chứ không tạo dòng mới.
    /// </summary>
    private async Task GanDongHoAsync(TakeQuizViewModel moHinh, Guid userId, bool laCauDau)
    {
        var quizId = moHinh.Quiz.Id;
        var bayGio = DateTime.UtcNow;

        var dangMo = (await Uow.QuizStarts.FindAsync(
                s => s.UserId == userId && s.QuizId == quizId && s.ConsumedAt == null))
            .OrderByDescending(s => s.StartedAt).ToList();
        var moiNhat = dangMo.FirstOrDefault();

        var hanhDong = ExamClock.OnOpen(moiNhat?.StartedAt, bayGio, moHinh.Quiz.TimeLimitSeconds, laCauDau);
        if (hanhDong == ExamClock.OpenAction.Resume && moiNhat != null)
        {
            moHinh.ElapsedMs = (long)Math.Max(0, (bayGio - moiNhat.StartedAt).TotalMilliseconds);
            moHinh.FreshStart = false;
            return;
        }

        // Bắt đầu lượt mới: đóng mọi mốc cũ còn mở (lượt bỏ dở đã hết hạn) rồi ghi mốc mới.
        // Không đóng thì chúng nằm lại mãi, và lần nộp sau có thể nhặt nhầm một mốc cũ.
        foreach (var cu in dangMo)
        {
            // FindAsync trả thực thể KHÔNG theo dõi — nạp lại bằng khoá để EF ghi được thay đổi.
            var theoDoi = await Uow.QuizStarts.GetByIdAsync(cu.Id);
            if (theoDoi != null) theoDoi.ConsumedAt = bayGio;
        }
        await Uow.QuizStarts.AddAsync(new Zenith.Domain.Entities.QuizStart
        {
            UserId = userId,
            QuizId = quizId,
            StartedAt = bayGio
        });
        await Uow.SaveChangesAsync();

        moHinh.ElapsedMs = 0;
        moHinh.FreshStart = true;
    }

    /// <summary>
    /// 🆕 (2026-09-01) Câu tiếp theo của một lượt làm bài THÍCH ỨNG.
    ///
    /// ━━ VÌ SAO PHẢI LÀ POST VÀ PHẢI DO MÁY CHỦ CHẤM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Câu hỏi kế tiếp phụ thuộc vào việc các câu trước ĐÚNG hay SAI. Đáp án đúng chỉ có ở máy
    /// chủ — không thể gửi xuống trình duyệt để tự chấm, vì làm vậy là đưa luôn đáp án cho
    /// người làm bài. Nên trình duyệt gửi lên những gì nó đã CHỌN, máy chủ tự chấm rồi quyết
    /// định câu tiếp theo. Đó cũng là lý do không dùng link GET như bài thường: trạng thái
    /// "đã trả lời gì" là một tập dữ liệu, không nhét vừa một tham số URL cho tử tế.
    ///
    /// Không lưu tiến trình dở dang xuống DB (sẽ cần thêm một bảng nữa cho một thứ chỉ sống
    /// vài phút); trạng thái đi theo request. Người học đóng tab giữa chừng thì mất lượt đó —
    /// hành vi này giống hệt bài thường trước nay, nên không phải bước lùi.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Next(Guid quizId, string? answersJson)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _getDetail.HandleAsync(new GetQuizDetailQuery { QuizId = quizId, UserId = userId.Value });
        if (!result.IsSuccess || result.Data == null) { TempData["Error"] = result.Message; return RedirectToAction("Index"); }

        var quiz = result.Data;
        var questions = quiz.Questions.OrderBy(x => x.OrderIndex).ToList();
        if (questions.Count == 0) { TempData["Error"] = "Bài quiz chưa có câu hỏi nào"; return RedirectToAction("Index"); }

        var answers = ParseAnswers(answersJson);

        // Chấm lại toàn bộ các câu đã trả lời, theo đúng thứ tự người học đã làm, để suy ra
        // mức khó tiếp theo. Chấm lại từ đầu mỗi lần (thay vì mang theo một "điểm năng lực"
        // đang chạy) khiến kết quả không phụ thuộc gì vào lịch sử request — giả mạo một bước
        // giữa chừng cũng không làm lệch được trạng thái tích luỹ.
        // 🔧 (2026-09-04, đợt 6) Lịch sử nay mang ĐỘ KHÓ THANG LOGIT thay vì bậc 1-3.
        //
        // Vì sao đổi: bậc 1-3 làm mất toàn bộ độ phân giải mà ItemCalibrationJob đo được. Hai
        // câu cùng bậc 3 nhưng một câu b = 0.8 còn câu kia b = 3.5 nói lên hai chuyện rất khác
        // nhau về người trả lời đúng chúng; gộp cả hai thành "khó" là vứt đi thông tin đã tốn
        // công thu thập. AbilityEstimator.DifficultyOf tự lo phần thoái lui về nhãn AI cho các
        // câu chưa hiệu chuẩn, nên chỗ này không cần phân biệt hai loại câu.
        var history = new List<AbilityEstimator.Response>();
        var daTraLoiThat = new List<Guid>();
        foreach (var (questionId, selected) in answers)
        {
            var question = questions.FirstOrDefault(x => x.Id == questionId);
            if (question == null) continue;   // id lạ (URL bị sửa tay) — bỏ qua, không nhận
            daTraLoiThat.Add(questionId);
            history.Add(new AbilityEstimator.Response(
                AbilityEstimator.DifficultyOf(question),
                // 🔧 (2026-09-02, đợt 4) Dùng chung luật chấm với lúc nộp bài. Lệch nhau thì
                // bậc thang độ khó đi theo một kết quả, còn điểm số cuối cùng theo kết quả
                // khác — người học làm đúng mà bài vẫn dễ dần đi.
                AnswerMatcher.IsCorrect(question.Type, selected, question.CorrectAnswer)));
        }

        var testLength = quiz.AdaptiveLength > 0
            ? Math.Min(quiz.AdaptiveLength, questions.Count)
            : questions.Count;

        // Đã đủ số câu ⇒ không còn câu nào để hiện; view đã chuyển sang nút "Nộp bài" từ trước
        // nên bình thường không rơi vào đây. Vẫn phải xử lý phòng khi người dùng bấm lùi/tiến.
        if (history.Count >= testLength)
            return RedirectToAction("Take", new { id = quizId });

        // 🔧 (2026-09-04, đợt 6) Dùng danh sách id ĐÃ LỌC, không dùng answers.Keys.
        //
        // Vòng lặp trên đã bỏ qua mọi id không thuộc bài này (URL sửa tay). Nhưng nếu vẫn
        // truyền answers.Keys xuống thì hai con số rời nhau: history.Count (dùng làm "đã làm
        // mấy câu") đếm câu THẬT, còn answeredIds lại chứa cả id giả. Một POST tự dựng thêm
        // một GUID bịa sẽ làm bộ đếm "n/N" và cờ IsLastQuestion lệch so với số câu thực sự đã
        // phục vụ. Lấy id từ chính vòng lọc thì hai con số không thể rời nhau được nữa.
        var (next, ability, usedIrt) = AdaptiveQuizEngine.PickNextSmart(
            questions, daTraLoiThat, history);
        if (next == null) return RedirectToAction("Take", new { id = quizId });

        // ⚠️ KHÔNG trả lại nguyên văn answersJson người dùng gửi lên. Chuỗi đó được nhúng vào
        // một khối <script> ở Take.cshtml, nên echo thẳng là mở đường cho chèn mã (chỉ cần
        // trong đáp án có "</script>"). Tuần tự hoá LẠI từ dictionary đã đọc và lọc: mọi khoá
        // đều chắc chắn là GUID, và System.Text.Json mặc định thoát < > & thành <>&.
        var safeAnswersJson = System.Text.Json.JsonSerializer.Serialize(
            daTraLoiThat.ToDictionary(id => id.ToString(), id => answers[id]));

        var moHinhKe = BuildTakeModel(quiz, next, history.Count, safeAnswersJson, ability, usedIrt);
        // 🆕 (đợt 23) Câu thứ hai trở đi: không bao giờ là "câu đầu", nên đồng hồ đã hết thì vẫn
        // giữ mốc cũ và trang tự nộp — xem ExamClock.OnOpen.
        await GanDongHoAsync(moHinhKe, userId.Value, laCauDau: false);
        return View("Take", moHinhKe);
    }

    /// <summary>Dựng mô hình cho một câu hỏi của bài thích ứng.</summary>
    private static TakeQuizViewModel BuildTakeModel(
        Zenith.Domain.Entities.Quiz quiz,
        Zenith.Domain.Entities.Question question,
        int answeredCount,
        string answersJson,
        double ability,
        bool usedIrt)
    {
        var testLength = quiz.AdaptiveLength > 0
            ? Math.Min(quiz.AdaptiveLength, quiz.Questions.Count)
            : quiz.Questions.Count;

        return new TakeQuizViewModel
        {
            Quiz            = quiz,
            Question        = question,
            QuestionIndex   = answeredCount,
            TotalQuestions  = testLength,
            IsAdaptive      = true,
            AnswersJson     = answersJson,
            // 🔧 (2026-09-04, đợt 6) Nhãn độ khó suy LẠI từ thang logit thay vì đọc thẳng cột bậc.
            //
            // Nói cho đúng: hôm nay hai nguồn KHÔNG THỂ lệch nhau — ItemCalibrationJob ghi
            // CalibratedDifficulty và DifficultyLevel trong CÙNG một SaveChangesAsync, và
            // GenerateMockExamCommand cũng chép cả bốn cột cùng lúc. Nên phép quy đổi này cho
            // ra đúng question.DifficultyLevel ở mọi đầu vào có thật.
            //
            // Vẫn giữ, vì nó biến một BẤT BIẾN NGẦM ("hai cột luôn được ghi cùng nhau") thành
            // một phép tính tường minh: ngày nào có ai ghi cột logit ở một đường khác mà quên
            // cột bậc, màn hình vẫn hiện đúng thay vì hiện hai con số mâu thuẫn. Chi phí là
            // một phép so sánh. KHÔNG được đọc chú thích này thành "hai cột đang lệch nhau".
            DifficultyLevel = ItemCalibration.ToDifficultyLevel(AbilityEstimator.DifficultyOf(question)),
            IsLastQuestion  = answeredCount >= testLength - 1,
            Ability         = ability,
            UsesIrt         = usedIrt
        };
    }

    /// <summary>
    /// Đọc {"guid":"đáp án"} từ trình duyệt. Dữ liệu này đến từ phía người dùng nên phải coi
    /// là không đáng tin: JSON hỏng, khoá không phải GUID, hay id không thuộc bài đều chỉ được
    /// phép làm mất câu đó, không được phép làm sập trang.
    /// Dùng Dictionary thường (giữ thứ tự chèn của .NET trong thực tế không bảo đảm về mặt hợp
    /// đồng, nhưng ở đây thứ tự chỉ ảnh hưởng đường đi của bậc thang, không ảnh hưởng điểm số).
    /// </summary>
    private static Dictionary<Guid, string> ParseAnswers(string? json)
    {
        var answers = new Dictionary<Guid, string>();
        if (string.IsNullOrWhiteSpace(json)) return answers;

        try
        {
            var raw = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (raw == null) return answers;

            foreach (var (key, value) in raw)
                if (Guid.TryParse(key, out var id))
                    answers[id] = value ?? string.Empty;
        }
        catch (System.Text.Json.JsonException)
        {
            // JSON hỏng ⇒ coi như chưa trả lời câu nào; người học bắt đầu lại từ mức trung bình.
        }

        return answers;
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
