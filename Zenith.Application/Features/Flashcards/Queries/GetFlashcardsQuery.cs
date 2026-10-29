using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Flashcards.Queries;

public class GetFlashcardsQuery { public Guid UserId { get; set; } public Guid? DocumentId { get; set; } }

public class GetFlashcardsQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetFlashcardsQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<List<FlashcardDto>>> HandleAsync(GetFlashcardsQuery query, CancellationToken ct = default)
    {
        var cards = await _uow.Flashcards.GetByUserIdAsync(query.UserId, query.DocumentId, ct);

        // Chốt MỘT mốc thời gian cho cả danh sách — nếu mỗi thẻ tự gọi DateTime.UtcNow thì hai
        // thẻ cạnh nhau có thể tính xác suất nhớ theo hai mốc lệch nhau vài mili-giây; không sai
        // đáng kể nhưng làm kết quả không tái lập được khi kiểm thử.
        var now = DateTime.UtcNow;

        // 🆕 (2026-09-02, đợt 4) Bộ tham số riêng của người học — đọc MỘT lần cho cả danh
        // sách. Nếu để mapper tự đọc thì mỗi thẻ là một truy vấn Users, và trang có 200 thẻ
        // sẽ nã 200 truy vấn giống hệt nhau xuống DB.
        var user = await _uow.Users.GetByIdAsync(query.UserId, ct);
        var parameters = FsrsPersonalization.Parse(user?.FsrsParametersJson);

        var dtos = cards
            .Select(c => Zenith.Application.Features.Flashcards.FlashcardMapper.ToDto(c, now, parameters: parameters))
            .ToList();
        return Result<List<FlashcardDto>>.Success(dtos);
    }
}
