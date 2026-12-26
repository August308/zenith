using Zenith.Application.Common.DTOs.Document;
using Zenith.Application.Common.DTOs.Search;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Search.Queries;

/// <summary>🆕 (2026-08-25) Query tìm kiếm tổng hợp Document/Quiz/Flashcard — trước đây _Layout.cshtml
/// có sẵn UI modal ⌘K nhưng handleSearch() chỉ show "Đang tìm..." mãi mãi, không có backend.</summary>
public class GlobalSearchQuery
{
    public Guid UserId { get; set; }
    public string Query { get; set; } = string.Empty;
    public int MaxPerCategory { get; set; } = 5;

    /// <summary>
    /// 🆕 (2026-12-13, đợt 54.1) Nhóm game có bật không (FeatureFlags.Gamification). Tắt ⇒ không trả bài "🎯 Thử thách ngày"
    /// — cùng luật với danh sách /quiz (DailyChallengeRules.HiddenFromLists). Mặc định CÓ để chỗ gọi cũ giữ hành vi.
    /// </summary>
    public bool IncludeGamification { get; set; } = true;
}

public class GlobalSearchQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GlobalSearchQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<List<SearchResultDto>> HandleAsync(GlobalSearchQuery query, CancellationToken ct = default)
    {
        var results = new List<SearchResultDto>();
        var q = query.Query?.Trim() ?? string.Empty;
        if (q.Length < 2) return results; // Tránh query 1 ký tự trả về quá nhiều kết quả nhiễu

        var documents = await _uow.Documents.GetByUserIdAsync(query.UserId, ct);
        results.AddRange(documents
            .Where(d => d.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(query.MaxPerCategory)
            .Select(d => new SearchResultDto
            {
                Type = "document", Icon = "📄", Title = d.Title,
                Subtitle = d.Status.Label(), Url = $"/document/detail/{d.Id}"
            }));

        var quizzes = await _uow.Quizzes.GetByUserIdAsync(query.UserId, ct);
        results.AddRange(quizzes
            // 🔧 (đợt 54.1) Lọc TRƯỚC Take: lọc sau thì bài bị ẩn vẫn chiếm chỗ trong 5 kết quả.
            .Where(qz => !Zenith.Application.Features.Quizzes.DailyChallengeRules.HiddenFromLists(query.IncludeGamification, qz.Title))
            .Where(qz => qz.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(query.MaxPerCategory)
            .Select(qz => new SearchResultDto
            {
                Type = "quiz", Icon = "📝", Title = qz.Title,
                Subtitle = $"{qz.TotalQuestions} câu hỏi", Url = $"/quiz/take/{qz.Id}"
            }));

        var flashcards = await _uow.Flashcards.GetByUserIdAsync(query.UserId, null, ct);
        results.AddRange(flashcards
            .Where(f => f.Front.Contains(q, StringComparison.OrdinalIgnoreCase) || f.Back.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(query.MaxPerCategory)
            .Select(f => new SearchResultDto
            {
                Type = "flashcard", Icon = "🗂️", Title = f.Front,
                Subtitle = f.Back.Length > 60 ? f.Back[..60] + "…" : f.Back, Url = "/flashcard"
            }));

        return results;
    }
}
