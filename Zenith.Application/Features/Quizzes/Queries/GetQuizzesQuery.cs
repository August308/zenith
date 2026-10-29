using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Queries;

public class GetQuizzesQuery { public Guid UserId { get; set; } }

public class GetQuizzesQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetQuizzesQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<List<QuizDto>>> HandleAsync(GetQuizzesQuery query, CancellationToken ct = default)
    {
        var quizzes = await _uow.Quizzes.GetByUserIdAsync(query.UserId, ct);
        var dtos = new List<QuizDto>();
        foreach (var q in quizzes)
        {
            var attempts = await _uow.Quizzes.GetAttemptsAsync(query.UserId, q.Id, ct);
            dtos.Add(new QuizDto
            {
                Id = q.Id, Title = q.Title, TotalQuestions = q.TotalQuestions,
                AttemptCount = attempts.Count,
                LastScore = attempts.FirstOrDefault()?.Score,
                CreatedAt = q.CreatedAt
            });
        }
        return Result<List<QuizDto>>.Success(dtos);
    }
}
