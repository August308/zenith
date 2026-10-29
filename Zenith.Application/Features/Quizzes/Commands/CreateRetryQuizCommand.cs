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
                OrderIndex      = i                 // đánh số lại liền mạch cho màn làm bài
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

            // Bài làm lại LUÔN ở chế độ thường, kể cả khi bài gốc là bài thích ứng: mục đích
            // ở đây là kiểm tra lại đúng những câu đã sai, không phải dò lại mức năng lực.
            IsAdaptive     = false,
            AdaptiveLength = 0
        };

        await _uow.Quizzes.AddAsync(quiz, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(command.UserId,
            "RetryQuiz:" + quiz.Id,
            System.Text.Json.JsonSerializer.Serialize(new
            {
                tuAttempt = command.AttemptId,
                quizGoc   = goc.Id,
                soCau     = banSao.Count
            }), ct);
        await _uow.SaveChangesAsync(ct);

        return Result<QuizDto>.Success(
            new QuizDto { Id = quiz.Id, Title = quiz.Title, TotalQuestions = quiz.TotalQuestions, CreatedAt = quiz.CreatedAt },
            $"Đã tạo bài gồm {banSao.Count} câu bạn vừa làm sai.");
    }
}
