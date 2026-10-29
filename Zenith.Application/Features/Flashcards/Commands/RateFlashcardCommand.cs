using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Flashcards.Commands;

public class RateFlashcardCommand { public Guid UserId { get; set; } public RateFlashcardDto Dto { get; set; } = null!; }

/// <summary>
/// 🔧 (2026-09-01) NÂNG CẤP: SM-2 → FSRS v5.
///
/// Bản cũ tính lịch ngay tại đây bằng 4 dòng switch-case SM-2 (nhân Interval với EaseFactor).
/// Bản mới GỌI FsrsScheduler — toàn bộ phần toán nằm trong hàm thuần có unit test riêng, còn
/// handler này chỉ làm đúng việc của nó: đọc thẻ, gọi thuật toán, ghi trạng thái mới xuống DB.
/// Nhờ tách như vậy, muốn kiểm chứng công thức FSRS thì không cần dựng cả DbContext.
/// </summary>
public class RateFlashcardCommandHandler
{
    private readonly IUnitOfWork _uow;
    public RateFlashcardCommandHandler(IUnitOfWork uow) { _uow = uow; }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 25) Hai lượt chấm cùng một thẻ cách nhau ít hơn khoảng này được coi là
    /// trùng. 3 giây đủ rộng cho bấm đúp và lặp phím, mà vẫn ngắn hơn hẳn thời gian thật để lật
    /// và đọc lại một thẻ.
    /// </summary>
    public static readonly TimeSpan KhoangChongChamTrung = TimeSpan.FromSeconds(3);

    public async Task<Result<FlashcardDto>> HandleAsync(RateFlashcardCommand command, CancellationToken ct = default)
    {
        // 🆕 (2026-10-21, đợt 25) Thân yêu cầu rỗng hoặc sai định dạng thì MVC gán Dto = null.
        // Không chặn ở đây thì dòng dưới ném NullReferenceException và người học thấy trang lỗi 500.
        if (command.Dto == null)
            return Result<FlashcardDto>.ValidationError(new List<string> { "Thiếu dữ liệu đánh giá" });

        var card = await _uow.Flashcards.GetByIdAsync(command.Dto.FlashcardId, ct);
        if (card == null || card.UserId != command.UserId)
            return Result<FlashcardDto>.NotFound("Không tìm thấy thẻ ghi nhớ");

        if (command.Dto.Rating < 1 || command.Dto.Rating > 4)
            return Result<FlashcardDto>.ValidationError(new List<string> { "Mức đánh giá phải từ 1 đến 4" });

        var now = DateTime.UtcNow;

        // 🆕 (2026-10-21, đợt 25) CHẶN CHẤM TRÙNG. Cùng một thẻ vừa được chấm cách đây chưa tới
        // vài giây thì đây gần như chắc chắn là yêu cầu lặp (bấm đúp, giữ phím, mạng gửi lại),
        // không phải một lượt ôn thật — giao diện đã chuyển sang thẻ khác ngay sau lượt chấm đầu.
        // Nếu vẫn tính thì FSRS coi như người học ôn lại sau ~0 giây: độ ổn định và lịch ôn của
        // thẻ bị đẩy lệch. Trả về trạng thái hiện tại, KHÔNG đổi gì, để phía trình duyệt vẫn đi tiếp.
        // 🔧 (2026-10-21, đợt 26) Đọc bộ tham số FSRS TRƯỚC bước chặn chấm trùng (trước đây đọc riêng
        // một lần nữa bên trong khối chặn) — một lượt đọc người dùng cho cả hai nhánh.
        // 🆕 (2026-09-02, đợt 4) Dùng bộ 19 tham số RIÊNG của người học nếu đã học được.
        // Null ⇒ Review() tự rơi về bộ mặc định của cộng đồng.
        var user = await _uow.Users.GetByIdAsync(command.UserId, ct);
        var parameters = FsrsPersonalization.Parse(user?.FsrsParametersJson);

        if (card.LastReviewAt is DateTime lanTruoc && now - lanTruoc < KhoangChongChamTrung)
            return Result<FlashcardDto>.Success(FlashcardMapper.ToDto(card, now, parameters: parameters));

        // Thẻ tạo TRƯỚC khi nâng cấp chưa có trạng thái FSRS (Stability = 0). Quy đổi từ dữ liệu
        // SM-2 cũ thay vì coi như thẻ mới — nếu reset, một thẻ đang hẹn 60 ngày sẽ bị kéo về 1
        // ngày và người học phải học lại từ đầu cả bộ thẻ.
        var memory = card.Stability > 0
            ? new FsrsScheduler.CardMemory(card.Stability, card.Difficulty, card.State, card.Repetitions, card.Lapses)
            : FsrsScheduler.FromLegacySm2(card.Interval, card.EaseFactor, card.Repetitions);

        var outcome = FsrsScheduler.Review(
            current:       memory,
            rating:        (FlashcardRating)command.Dto.Rating,
            lastReviewUtc: card.LastReviewAt,
            nowUtc:        now,
            parameters:    parameters);

        card.Stability    = outcome.Stability;
        card.Difficulty   = outcome.Difficulty;
        card.State        = outcome.State;
        card.Repetitions  = outcome.Repetitions;
        card.Lapses       = outcome.Lapses;
        card.Interval     = outcome.IntervalDays;
        card.NextReviewAt = outcome.NextReviewAtUtc;
        card.LastReviewAt = now;

        await _uow.Flashcards.UpdateAsync(card, ct);
        await _uow.SaveChangesAsync(ct);

        // Ghi kèm số liệu FSRS vào metadata — sau này muốn HUẤN LUYỆN bộ 19 tham số riêng cho
        // từng người học thì đây chính là dữ liệu đầu vào cần có (mức đánh giá + độ bền + xác
        // suất nhớ tại thời điểm ôn). Không ghi ngay từ bây giờ thì vĩnh viễn không đủ lịch sử
        // để cá nhân hoá về sau.
        var metadata = System.Text.Json.JsonSerializer.Serialize(new
        {
            rating         = command.Dto.Rating,
            stability      = Math.Round(outcome.Stability, 4),
            difficulty     = Math.Round(outcome.Difficulty, 4),
            retrievability = Math.Round(outcome.RetrievabilityAtReview, 4),
            intervalDays   = outcome.IntervalDays,
            state          = (int)outcome.State,

            // 🆕 (2026-09-02, đợt 4) Đánh dấu lần ôn này được tính bằng bộ tham số nào. Không
            // có cờ này thì sau khi cá nhân hoá bật lên, nhìn vào nhật ký sẽ không phân biệt
            // được đâu là dữ liệu của mô hình cũ, đâu là của mô hình mới.
            personalized   = parameters != null
        });
        await _uow.ActivityLogs.LogAsync(command.UserId, "ReviewFlashcard:" + card.Id, metadata, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<FlashcardDto>.Success(FlashcardMapper.ToDto(card, now, parameters: parameters));
    }
}
