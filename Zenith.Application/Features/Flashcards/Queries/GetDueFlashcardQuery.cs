using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Flashcards.Queries;

public class GetDueFlashcardQuery { public Guid UserId { get; set; } }

public class GetDueFlashcardQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetDueFlashcardQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<FlashcardDto?>> HandleAsync(GetDueFlashcardQuery query, CancellationToken ct = default)
    {
        var cards = await _uow.Flashcards.GetDueForReviewAsync(query.UserId, ct);
        if (!cards.Any()) return Result<FlashcardDto?>.Success(null, "Không còn thẻ nào cần ôn");

        // 🆕 (2026-09-02, đợt 4) Bộ tham số riêng của người học (null ⇒ dùng bộ mặc định).
        // Phải đọc ở ĐÂY chứ không phải trong mapper: mapper là hàm thuần, không được chạm DB.
        var user = await _uow.Users.GetByIdAsync(query.UserId, ct);
        var parameters = FsrsPersonalization.Parse(user?.FsrsParametersJson);

        // 🔧 (2026-09-01) Dựng DTO qua FlashcardMapper để có sẵn số liệu FSRS: xác suất còn nhớ
        // và khoảng cách xem trước cho cả 4 nút. Màn ôn tập cần đúng 2 thứ đó.
        var card = cards.First();
        return Result<FlashcardDto?>.Success(
            Zenith.Application.Features.Flashcards.FlashcardMapper.ToDto(card, DateTime.UtcNow, parameters: parameters));
    }
}
