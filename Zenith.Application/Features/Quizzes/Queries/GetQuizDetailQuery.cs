using Zenith.Application.Features.Courses;
using Zenith.Application.Common;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Queries;

public class GetQuizDetailQuery { public Guid QuizId { get; set; } public Guid UserId { get; set; } }

public class GetQuizDetailQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetQuizDetailQueryHandler(IUnitOfWork uow) { _uow = uow; }

    /// <summary>
    /// GetWithQuestionsAsync(quizId) → validate UserId.
    /// 🔧 (2026-08-25) Trả về domain entity Quiz (không phải QuizDto) vì Views/Quiz/Take.cshtml
    /// đã có sẵn @model (Quiz, Question, int, int) dùng thẳng entity — QuizDto không có
    /// Questions nên không đủ dữ liệu dựng trang "1 câu/trang" (Focus mode).
    /// </summary>
    public async Task<Result<Quiz>> HandleAsync(GetQuizDetailQuery query, CancellationToken ct = default)
    {
        var quiz = await _uow.Quizzes.GetWithQuestionsAsync(query.QuizId, ct);
        if (quiz == null || !await CourseRules.CanReadQuizAsync(_uow, quiz, query.UserId, ct))
            return Result<Quiz>.NotFound("Không tìm thấy bài quiz");

        return Result<Quiz>.Success(quiz);
    }
}
