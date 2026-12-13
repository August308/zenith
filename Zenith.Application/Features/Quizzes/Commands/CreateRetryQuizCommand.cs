using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Courses;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Features.Quizzes.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

public class CreateRetryQuizCommand
{
    public Guid UserId { get; set; }
    public Guid AttemptId { get; set; }
}

/// <summary>
/// 🆕 (2026-09-02, đợt 4) LÀM LẠI CHỈ NHỮNG CÂU ĐÃ SAI.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nút "Làm lại" hiện có bắt làm lại CẢ BÀI. Người sai 3/20 câu phải trả lời lại 17 câu họ đã
/// chứng minh là nắm vững — vừa chán vừa vô ích, và tệ hơn: điểm lần hai gần như chắc chắn
/// cao hơn nhờ 17 câu dễ đó, nên con số không phản ánh việc họ đã sửa được chỗ hổng hay chưa.
///
/// ━━ VÌ SAO TẠO BÀI MỚI, KHÔNG PHẢI "LÀM DỞ" BÀI CŨ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Phương án đầu tiên nghĩ tới là mở lại đúng bài cũ nhưng chỉ hiện những câu sai. Đã loại,
/// vì nó tạo ra một lượt làm bài KHÔNG PHỦ HẾT bài quiz, và điều đó buộc phải sửa luật đếm ở
/// bốn nơi khác nhau (chấm điểm, dựng trang kết quả, phân tích điểm yếu, kế hoạch ôn tập) để
/// những câu không được hỏi không bị tính là sai. Đó đúng là loại thay đổi mà dự án này đã
/// phải chữa ba lần với chế độ thích ứng — và lần nào cũng sót một nơi.
///
/// Tạo một bài quiz MỚI gồm bản sao của các câu sai thì mọi thứ phía sau không phải biết gì
/// cả: nó là một bài quiz bình thường, đầy đủ, chấm theo luật cũ. Không thêm một luật nào,
/// không có nơi thứ năm để sót.
///
/// Cái giá là các bản ghi Question bị nhân bản. Chấp nhận có ý thức: một câu hỏi vài trăm ký
/// tự là rẻ, còn một luật đếm rải ở bốn nơi thì đắt mãi mãi.
///
/// ━━ 🔧 (2026-11-25, đợt 45) MỖI LƯỢT CHỈ MỘT BÀI LÀM LẠI, VÀ BÀI LÀM LẠI KHÔNG CÓ XP ━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bản cũ tạo bài mới ở MỌI cú bấm. Trang Kết quả vừa hiện đáp án đúng, nên bấm "Làm lại câu sai" mười lần trên cùng
/// một lượt rồi nộp đúng hết là mười lần +50 XP — XP và bảng xếp hạng đo số cú bấm chứ không đo việc học. Nay:
///   • bài làm lại mang Quiz.RetryOfAttemptId; bấm lại trên cùng lượt thì trả về ĐÚNG bài đã tạo (làm lại bao nhiêu
///     lần tuỳ ý, đó là luyện tập), có chỉ mục duy nhất chặn ca hai cú bấm song song;
///   • SubmitQuizCommandHandler không cộng XP cho bài làm lại (AttemptScoring.EarnsXp) và bảng xếp hạng bỏ qua nó.
/// Lượt làm vẫn được lưu đủ: phân tích điểm yếu cần biết người học đã sửa được câu sai hay chưa.
/// </summary>
public class CreateRetryQuizCommandHandler
{
    /// <summary>Tiền tố tên bài để người học nhận ra ngay trong danh sách quiz.</summary>
    public const string TitlePrefix = "Làm lại câu sai: ";

    private readonly IUnitOfWork _uow;
    private readonly GetQuizAttemptQueryHandler _getAttempt;

    public CreateRetryQuizCommandHandler(IUnitOfWork uow, GetQuizAttemptQueryHandler getAttempt)
    { _uow = uow; _getAttempt = getAttempt; }

    public async Task<Result<QuizDto>> HandleAsync(CreateRetryQuizCommand command, CancellationToken ct = default)
    {
        var attempt = await _getAttempt.HandleAsync(new GetQuizAttemptQuery
        {
            AttemptId = command.AttemptId,
            UserId    = command.UserId
        }, ct);

        if (!attempt.IsSuccess || attempt.Data == null)
            return Result<QuizDto>.NotFound(attempt.Message);

        // 🔧 (2026-11-25, đợt 45) Lượt này đã có bài làm lại ⇒ mở lại đúng bài đó, không tạo thêm. Đặt SAU bước kiểm
        // quyền ở trên: chỉ chủ lượt làm mới được biết lượt đó đã có bài làm lại hay chưa.
        if (await TimBaiLamLaiAsync(command, ct) is { } daCo)
            return DaCoBaiLamLai(daCo);

        // Danh sách câu sai lấy THẲNG từ kết quả đã chấm — không chấm lại ở đây. Xem giải
        // thích ở CreateFlashcardsFromMistakesCommandHandler: chấm lại là tạo thêm một nơi
        // nữa có luật chấm, và các nơi đó rồi sẽ lệch nhau.
        var wrongIds = attempt.Data.Questions
            .Where(q => !q.IsCorrect)
            .Select(q => q.QuestionId)
            .ToHashSet();

        if (wrongIds.Count == 0)
            return Result<QuizDto>.Failure("Bài này bạn làm đúng hết — không có câu nào để làm lại.");

        var goc = await _uow.Quizzes.GetWithQuestionsAsync(attempt.Data.QuizId, ct);
        if (goc == null || !await CourseRules.CanSubmitQuizAsync(_uow, goc, command.UserId, ct))
            return Result<QuizDto>.NotFound("Bài quiz gốc không còn tồn tại.");

        var banSao = goc.Questions
            .Where(q => wrongIds.Contains(q.Id))
            .OrderBy(q => q.OrderIndex)
            .Select((q, i) => new Question
            {
                Content         = q.Content,
                OptionsJson     = q.OptionsJson,
                CorrectAnswer   = q.CorrectAnswer,
                Explanation     = q.Explanation,
                Topic           = q.Topic,          // giữ nguyên nhãn để lần đo sau so sánh được
                Type            = q.Type,
                DifficultyLevel = q.DifficultyLevel,
                OrderIndex      = i,                // đánh số lại liền mạch cho màn làm bài
                // 🆕 (2026-11-30, đợt 46) Trỏ về CÂU GỐC (luôn là gốc cuối cùng, kể cả khi làm lại một bài làm lại) để lớp
                // bằng chứng biết đây là lần GẶP LẠI — trước đây bản sao mang Id mới nên lần làm lại ngay sau khi xem đáp
                // án được đếm như một câu chưa từng gặp, và "làm lại câu sai" là cách nhanh nhất để "hết yếu".
                SourceQuestionId      = q.SourceQuestionId ?? q.Id,
                DistractorNotesJson   = DistractorNotes.Copy(q.DistractorNotesJson),
                // Độ khó của NỘI DUNG không đổi khi sao chép (cùng lập luận với đề thi thử).
                CalibratedDifficulty  = q.CalibratedDifficulty,
                CalibrationSampleSize = q.CalibrationSampleSize,
                CalibratedAt          = q.CalibratedAt,
                CognitiveLevel        = q.CognitiveLevel
            })
            .ToList();

        if (banSao.Count == 0)
            return Result<QuizDto>.Failure("Không tìm thấy câu hỏi gốc của những câu đã sai.");

        // Tên bài KHÔNG chồng tiền tố khi làm lại của một bài vốn đã là bài làm lại — nếu
        // không, sau ba lần sẽ thành "Làm lại câu sai: Làm lại câu sai: Làm lại câu sai: ...".
        var tenGoc = goc.Title.StartsWith(TitlePrefix, StringComparison.Ordinal)
            ? goc.Title[TitlePrefix.Length..]
            : goc.Title;

        var quiz = new Quiz
        {
            UserId         = command.UserId,
            DocumentId     = goc.DocumentId,
            Title          = TitlePrefix + tenGoc,
            TotalQuestions = banSao.Count,
            IsActive       = true,
            Questions      = banSao,
            RetryOfAttemptId = command.AttemptId,   // 🆕 (đợt 45) đánh dấu để không có XP và chặn tạo trùng

            // Bài làm lại LUÔN ở chế độ thường, kể cả khi bài gốc là bài thích ứng: mục đích
            // ở đây là kiểm tra lại đúng những câu đã sai, không phải dò lại mức năng lực.
            IsAdaptive     = false,
            AdaptiveLength = 0
        };

        await _uow.Quizzes.AddAsync(quiz, ct);
        try
        {
            await _uow.SaveChangesAsync(ct);
        }
        // 🆕 (2026-11-25, đợt 45) Hai cú bấm song song cùng qua phép kiểm "đã có bài làm lại chưa" ở trên; chỉ mục duy
        // nhất (UserId, RetryOfAttemptId) chặn bản thứ hai. Tầng Application không biết EF nên bắt Exception chung, rồi
        // HỎI LẠI CSDL: có bài do request kia vừa tạo thì trả bài đó; không có thì đây là lỗi khác và phải nổ ra, không
        // được che bằng một câu "đã tạo" giả. Cùng cách CourseController.Enroll xử lý ghi danh trùng.
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            _uow.ClearTracking();
            if (await TimBaiLamLaiAsync(command, ct) is { } vuaTao) return DaCoBaiLamLai(vuaTao);
            throw;
        }

        await _uow.ActivityLogs.LogAsync(command.UserId,
            "RetryQuiz:" + quiz.Id,
            System.Text.Json.JsonSerializer.Serialize(new
            {
                tuAttempt = command.AttemptId,
                quizGoc   = goc.Id,
                soCau     = banSao.Count
            }), ct);
        await _uow.SaveChangesAsync(ct);

        // 🔧 (2026-12-13, đợt 54.1) Bỏ vế "nên không cộng XP": câu này hiện cho MỌI người ở đầu trang làm bài, kể cả khi nhóm
        // game tắt và XP không còn ở đâu trên giao diện. Ai bật nhóm game vẫn được báo ở trang kết quả (băng "không cộng XP").
        return Result<QuizDto>.Success(
            new QuizDto { Id = quiz.Id, Title = quiz.Title, TotalQuestions = quiz.TotalQuestions, CreatedAt = quiz.CreatedAt },
            $"Đã tạo bài gồm {banSao.Count} câu bạn vừa làm sai. Bài này để luyện lại, kết quả vẫn tính vào phân tích điểm yếu.");
    }

    /// <summary>Bài làm lại đã tạo từ lượt này (nếu có). Lọc theo UserId nên không bao giờ trả bài của người khác.</summary>
    private Task<Quiz?> TimBaiLamLaiAsync(CreateRetryQuizCommand command, CancellationToken ct)
        => _uow.Quizzes.FirstOrDefaultAsync(q => q.UserId == command.UserId && q.RetryOfAttemptId == command.AttemptId, ct);

    private static Result<QuizDto> DaCoBaiLamLai(Quiz q)
        => Result<QuizDto>.Success(
            new QuizDto { Id = q.Id, Title = q.Title, TotalQuestions = q.TotalQuestions, CreatedAt = q.CreatedAt },
            "Lượt này đã có bài làm lại — mở lại đúng bài đó. Làm bao nhiêu lần cũng được.");   // 🔧 (đợt 54.1) như trên
}
