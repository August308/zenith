using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Flashcards.Queries;

/// <summary>
/// 🆕 (2026-12-11, đợt 53) Trạng thái mô hình trí nhớ RIÊNG của một người học — ô "Nhịp quên của bạn" trên trang Ôn thẻ.
/// </summary>
/// <param name="Personalized">Đang dùng bộ tham số FSRS học từ chính lịch sử ôn của người này.</param>
/// <param name="UpdatedAtUtc">Lần cuối bộ riêng được nhận (job FSRS chạy mỗi Chủ nhật).</param>
/// <param name="ReviewCount">Số lần ôn thẻ đã ghi nhận.</param>
/// <param name="Threshold">Số lần ôn tối thiểu để job bắt đầu thử học bộ riêng.</param>
public sealed record FsrsStatusDto(bool Personalized, DateTime? UpdatedAtUtc, int ReviewCount, int Threshold)
{
    /// <summary>Phần trăm tiến tới ngưỡng, 0–100 — cho thanh tiến độ.</summary>
    public int ProgressPercent => Threshold <= 0 ? 100 : Math.Clamp(ReviewCount * 100 / Threshold, 0, 100);
    public int Remaining => Math.Max(0, Threshold - ReviewCount);
}

public class GetFsrsStatusQuery { public Guid UserId { get; set; } }

/// <summary>
/// Vì sao cho người học THẤY trạng thái này: "mô hình riêng của từng người" là điểm khác căn bản giữa Zenith và một trợ lý
/// chat thông thường, nhưng nếu nó chạy ngầm thì không ai biết nó tồn tại — kể cả hội đồng chấm. Nói thật luôn cả khi
/// CHƯA cá nhân hoá (đang dùng lịch chung, còn thiếu bao nhiêu lần ôn), không tô vẽ.
/// </summary>
public class GetFsrsStatusQueryHandler
{
    /// <summary>Trùng ngưỡng lọc của FsrsTrainingJob.MinReviewsToConsider (Infrastructure) — test giữ hai số khớp nhau.</summary>
    public const int Threshold = 150;

    private readonly IUnitOfWork _uow;
    public GetFsrsStatusQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<FsrsStatusDto> HandleAsync(GetFsrsStatusQuery query, CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(query.UserId, ct);
        var soLanOn = await _uow.ActivityLogs.CountByActionPrefixAsync(query.UserId, FsrsPersonalization.ReviewActionPrefix, ct);
        // Có chuỗi JSON nhưng hỏng thì Parse trả null ⇒ thực tế đang dùng lịch chung — nói đúng như vậy.
        var rieng = FsrsPersonalization.Parse(user?.FsrsParametersJson) != null;
        return new FsrsStatusDto(rieng, rieng ? user?.FsrsParametersUpdatedAt : null, soLanOn, Threshold);
    }
}
