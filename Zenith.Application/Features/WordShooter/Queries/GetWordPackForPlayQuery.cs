using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.WordShooter;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.WordShooter.Queries;

public class GetWordPackForPlayQuery
{
    public Guid UserId { get; set; }
    public Guid PackId { get; set; }

    /// <summary>
    /// Hạt giống để trộn thẻ.
    ///
    /// 🔧 (lượt soi thứ tư) Chú thích cũ ghi "để ván ĐẤU TAY ĐÔI dựng được cùng thứ tự trên hai máy"
    /// — SAI: không đường đấu nào gọi truy vấn này. WordShooterHub tự dựng danh sách thẻ và tự trộn
    /// bằng hạt giống riêng của nó, và nó phải làm vậy vì lịch sinh của ván đấu cố ý KHÔNG dùng cờ
    /// "đã vững" theo từng người (xem WordShooterRoomStore.BuildSchedule).
    ///
    /// Lý do thật để tham số hoá: hàm trộn trở nên TẤT ĐỊNH, nên test được thứ tự thẻ mà không phải
    /// chạy đi chạy lại cho tới khi ngẫu nhiên hợp ý. Nơi gọi duy nhất (WordShooterController.Play)
    /// truyền một số ngẫu nhiên mỗi lần vào.
    /// </summary>
    public int Seed { get; set; }
}

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Lấy một bộ để chơi: trộn thẻ, cắt xuống số thẻ một ván, đánh dấu thẻ
/// người học đã nắm chắc.
/// </summary>
public class GetWordPackForPlayQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetWordPackForPlayQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<WordShooterPlayDto>> HandleAsync(
        GetWordPackForPlayQuery query, CancellationToken ct = default)
    {
        var pack = await _uow.WordPacks.GetWithItemsAsync(query.PackId, ct);

        // Kiểm chủ sở hữu ở ĐÂY, không ở repository — xem chú thích IWordPackRepository.
        // Trả NotFound chứ không Unauthorized khi bộ của người khác: nói "không có quyền" là đã
        // xác nhận bộ đó tồn tại, tức để lộ thông tin cho người đang thử Id bừa.
        if (pack == null || pack.UserId != query.UserId || !pack.IsActive)
            return Result<WordShooterPlayDto>.NotFound("Bộ thẻ không tồn tại");

        // Lọc lại bằng CHÍNH luật chơi, dù bộ đã được lọc lúc sinh. Bộ có thể đã lưu từ trước khi
        // luật siết — ví dụ nếu MaxAnswerChars giảm từ 20 xuống 16 — và một thẻ không chơi được
        // lọt vào ván sẽ rơi tới đáy dù người chơi gõ đúng, trông y như game bị lỗi.
        var choiDuoc = pack.Items
            .Where(i => WordShooterRules.IsPlayable(i.Prompt, i.Answer))
            .OrderBy(i => i.OrderIndex)      // repository KHÔNG bảo đảm thứ tự — xem interface
            .ToList();

        if (choiDuoc.Count < WordShooterRules.MinCardsToPlay)
            return Result<WordShooterPlayDto>.Failure(
                $"Bộ này chỉ còn {choiDuoc.Count} thẻ chơi được, cần ít nhất {WordShooterRules.MinCardsToPlay}. " +
                "Bạn tạo lại bộ thẻ từ tài liệu giúp mình nhé.");

        // ── Trộn TẤT ĐỊNH theo hạt giống ────────────────────────────────────────────────────
        // new Random(seed) chứ không Random.Shared: cùng hạt giống ⇒ cùng thứ tự, nên ca test về
        // thứ tự thẻ tái lập được. Xem chú thích của Seed ở trên về việc điều này KHÔNG liên quan
        // tới ván đấu tay đôi.
        var rnd = new Random(query.Seed);
        var tron = choiDuoc.OrderBy(_ => rnd.Next()).Take(WordShooterRules.CardsPerRound(choiDuoc.Count)).ToList();

        // ── Thẻ nào người học đã nắm chắc ──────────────────────────────────────────────────
        //
        // 🔧 (2026-09-29, đợt 20 — lượt soi thứ tư) Dùng GetMasteredTextAsync, KHÔNG GetByUserIdAsync.
        //
        // Bản đầu nạp TOÀN BỘ flashcard của người học, có theo dõi thay đổi, mỗi lần bấm Chơi — chỉ
        // để dựng một tập chuỗi rồi bỏ đi. Bộ flashcard tăng vô hạn theo thời gian, và chính game
        // này còn bơm thêm vào mỗi ván. Phép đọc hẹp đẩy điều kiện lọc xuống SQL và chỉ lấy hai cột.
        var matChu = await _uow.Flashcards.GetMasteredTextAsync(
            query.UserId, WordShooterKnowledge.MinStabilityDays, ct);

        // Phép lọc SQL là LƯỚI THÔ, BuildKnownSet vẫn là nơi DUY NHẤT quyết định "thế nào là đã
        // vững" — nên Stability truyền vào là số THẬT từ cơ sở dữ liệu, không phải ngưỡng bịa lại.
        // Bịa lại thì nếu BuildKnownSet đổi phép so từ >= sang > là mọi thẻ bị loại và tính năng
        // chết hoàn toàn mà không lỗi nào nổ ra.
        var daVung = WordShooterKnowledge.BuildKnownSet(matChu.Select(m =>
            new WordShooterKnowledge.CardState(
                m.Front, m.Back, Zenith.Domain.Enums.FsrsState.Review, m.Stability)));

        return Result<WordShooterPlayDto>.Success(new WordShooterPlayDto
        {
            PackId = pack.Id,
            PackName = pack.Name,
            Cards = tron.Select(i => new WordCardDto
            {
                Id = i.Id,
                Prompt = i.Prompt,
                Answer = i.Answer,
                Hint = i.Hint,
                Known = WordShooterKnowledge.IsKnown(daVung, i.Answer)
            }).ToList()
        });
    }
}
