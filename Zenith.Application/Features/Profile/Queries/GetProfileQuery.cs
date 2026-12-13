using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Profile;
using Zenith.Domain.Common;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Profile.Queries;

public class GetProfileQuery
{
    public Guid UserId { get; set; }

    /// <summary>
    /// 🆕 (2026-12-13, đợt 54.1) Nhóm game có bật không. Tắt ⇒ ô "Quiz đã tạo" không đếm bài "🎯 Thử thách ngày" do job
    /// sinh — cùng luật với danh sách /quiz và Tổng quan (DailyChallengeRules.HiddenFromLists). Mặc định CÓ.
    /// </summary>
    public bool IncludeGamification { get; set; } = true;
}

/// <summary>
/// 🆕 (2026-08-29) F-AU-06 — đọc thông tin hồ sơ + vài con số thống kê.
/// Level luôn TÍNH LẠI từ XpPoints bằng LevelCalculator chứ không đọc thẳng cột User.Level,
/// vì cột đó có thể còn giữ giá trị cũ từ trước khi lỗi Level-không-cập-nhật được sửa
/// (xem chú thích trong LevelCalculator.cs).
/// </summary>
public class GetProfileQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetProfileQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<ProfileDto>> HandleAsync(GetProfileQuery query, CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(query.UserId, ct);
        if (user == null) return Result<ProfileDto>.NotFound("Không tìm thấy tài khoản");

        var docs      = await _uow.Documents.GetByUserIdAsync(query.UserId, ct);
        var quizzes   = await _uow.Quizzes.GetByUserIdAsync(query.UserId, ct);
        var attempts  = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);
        var flashcard = await _uow.Flashcards.GetByUserIdAsync(query.UserId, null, ct);

        return Result<ProfileDto>.Success(new ProfileDto
        {
            Id              = user.Id,
            FullName        = user.FullName,
            Email           = user.Email,
            AvatarUrl       = user.AvatarUrl,
            XpPoints        = user.XpPoints,
            Level           = LevelCalculator.CalculateLevel(user.XpPoints),
            XpIntoLevel     = LevelCalculator.XpIntoCurrentLevel(user.XpPoints),
            XpForNextLevel  = LevelCalculator.XpNeededForNextLevel(),
            LastLogin       = user.LastLogin,
            CreatedAt       = user.CreatedAt,
            TotalDocuments  = docs.Count,
            TotalQuizzes    = quizzes.Count(q => !Zenith.Application.Features.Quizzes.DailyChallengeRules.HiddenFromLists(query.IncludeGamification, q.Title)),
            TotalAttempts   = attempts.Count,
            TotalFlashcards = flashcard.Count
        });
    }
}
