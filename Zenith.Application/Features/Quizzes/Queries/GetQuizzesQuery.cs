using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Domain.Interfaces;
using Zenith.Domain.Interfaces.Repositories;

namespace Zenith.Application.Features.Quizzes.Queries;

public class GetQuizzesQuery { public Guid UserId { get; set; } }

public class GetQuizzesQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetQuizzesQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<List<QuizDto>>> HandleAsync(GetQuizzesQuery query, CancellationToken ct = default)
    {
        var quizzes = await _uow.Quizzes.GetByUserIdAsync(query.UserId, ct);
        // 🔧 (2026-11-23, đợt 43) Một truy vấn tóm tắt cho mọi quiz thay vì GetAttemptsAsync trong vòng lặp (N+1).
        var tomTat = await _uow.Quizzes.GetAttemptSummariesAsync(query.UserId, ct);
        var dtos = quizzes.Select(q =>
        {
            tomTat.TryGetValue(q.Id, out var t);
            return new QuizDto
            {
                Id = q.Id, Title = q.Title, TotalQuestions = q.TotalQuestions,
                AttemptCount = t?.Count ?? 0,
                LastScore = t?.LastScore,
                CreatedAt = q.CreatedAt
            };
        }).ToList();
        return Result<List<QuizDto>>.Success(dtos);
    }
}
