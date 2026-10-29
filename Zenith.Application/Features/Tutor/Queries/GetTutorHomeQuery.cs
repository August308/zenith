using Zenith.Application.Common;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Documents;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Tutor.Queries;

/// <summary>🆕 (2026-10-21, đợt 26) Dữ liệu cho màn mở đầu phiên gia sư: chủ đề nên học + tài liệu để chọn.</summary>
public class GetTutorHomeQuery
{
    public Guid UserId { get; set; }
}

public class TutorDocumentOption
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>Nhánh của sơ đồ tư duy (nếu tài liệu đã có) — mỗi nhánh là một chủ đề học được ngay.</summary>
    public List<string> Branches { get; set; } = new();
}

public class TutorHomeDto
{
    public IReadOnlyList<TutorPolicy.Candidate> Candidates { get; set; } = Array.Empty<TutorPolicy.Candidate>();
    public List<TutorDocumentOption> Documents { get; set; } = new();
    public bool HasQuizHistory { get; set; }
}

public class GetTutorHomeQueryHandler
{
    public const int MaxDocuments = 20;
    public const int MaxCandidates = 6;

    private readonly IUnitOfWork _uow;
    public GetTutorHomeQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<TutorHomeDto>> HandleAsync(GetTutorHomeQuery query, CancellationToken ct = default)
    {
        var baiLam = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);
        var taiLieu = await _uow.Documents.GetByUserIdAsync(query.UserId, ct);

        return Result<TutorHomeDto>.Success(new TutorHomeDto
        {
            Candidates = CandidatesFrom(baiLam, MaxCandidates),
            HasQuizHistory = baiLam.Count > 0,
            Documents = taiLieu
                .Where(d => d.Status == DocumentStatus.Ready && d.TotalChunks > 0)
                .Take(MaxDocuments)
                .Select(d => new TutorDocumentOption
                {
                    Id = d.Id,
                    Title = d.Title,
                    Branches = MindMap.Deserialize(d.MindMapJson)?.Branches.Select(b => b.Label).ToList() ?? new List<string>()
                })
                .ToList()
        });
    }

    /// <summary>
    /// Chủ đề nên học, tính từ bài làm THẬT bằng đúng hàm của trang Điểm yếu (BuildReport) — hai trang
    /// không bao giờ gọi một chủ đề là "yếu" theo hai cách khác nhau. Dùng lại ở bước chọn chủ đề kế
    /// tiếp sau mỗi lần kiểm tra (khi đó bài vừa nộp đã nằm trong danh sách).
    /// </summary>
    public static IReadOnlyList<TutorPolicy.Candidate> CandidatesFrom(IReadOnlyList<QuizAttempt> attemptsDesc, int max)
    {
        if (attemptsDesc == null || attemptsDesc.Count == 0) return Array.Empty<TutorPolicy.Candidate>();
        var baoCao = GetWeaknessReportQueryHandler.BuildReport(attemptsDesc);
        return TutorPolicy.Diagnose(
            baoCao.TopicStats.Select(t => new TutorPolicy.TopicStat(t.Topic, t.AdjustedPercent, t.TotalQuestions)),
            max);
    }
}
