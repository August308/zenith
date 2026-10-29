using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.WordShooter;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.WordShooter.Commands;

public class SaveWordShooterRunCommand
{
    public Guid UserId { get; set; }
    public SaveWordShooterRunDto Dto { get; set; } = null!;
    public bool IsDuel { get; set; }
}

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Lưu kết quả một ván và trả về danh sách thẻ bắn trượt.
///
/// ━━ CON SỐ NÀO TIN CLIENT, CON SỐ NÀO KHÔNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ván solo chấm điểm trên trình duyệt (xem WordShooterPlayDto để biết vì sao buộc phải vậy),
/// nên điểm gửi lên KHÔNG kiểm chứng được. Chấp nhận, với hai điều kiện bù lại:
///   • Điểm solo KHÔNG cộng XP và KHÔNG vào bảng xếp hạng — gian lận chỉ tự lừa chính mình.
///   • Mọi con số vẫn bị KẸP vào khoảng hợp lý trước khi ghi. Không phải để chống gian lận mà để
///     chống DỮ LIỆU RÁC: một lỗi JavaScript gửi lên Score = NaN → 0 hoặc Hits = 2 tỉ sẽ làm mọi
///     phép thống kê sau này sai mà không ai biết nguồn.
///
/// Riêng NỘI DUNG thẻ trượt thì KHÔNG tin client: client chỉ gửi Id, máy chủ tự tra lại prompt và
/// answer từ cơ sở dữ liệu. Tin nội dung client gửi thì một lời gọi giả có thể nhồi chữ bất kỳ
/// vào MissedJson, và chuỗi đó sẽ được hiện lại trên màn hình kết thúc ván.
/// </summary>
public class SaveWordShooterRunCommandHandler
{
    private readonly IUnitOfWork _uow;
    public SaveWordShooterRunCommandHandler(IUnitOfWork uow) { _uow = uow; }

    /// <summary>Trần thời lượng một ván: 2 giờ. Dài hơn nghĩa là người chơi để tab mở rồi đi.</summary>
    public const int MaxDurationSeconds = 7200;


    public async Task<Result<WordShooterRunDto>> HandleAsync(
        SaveWordShooterRunCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;

        var pack = await _uow.WordPacks.GetWithItemsAsync(dto.PackId, ct);
        if (pack == null || pack.UserId != command.UserId)
            return Result<WordShooterRunDto>.NotFound("Bộ thẻ không tồn tại");

        // Điểm cao nhất TRƯỚC ván này — phải đọc trước khi ghi ván mới, nếu không thì ván nào
        // cũng "phá kỷ lục" vì chính nó đã nằm trong phép so.
        var cu = await _uow.WordShooterRuns.FindAsync(
            r => r.UserId == command.UserId && r.WordPackId == dto.PackId, ct);
        var kyLucCu = cu.Count == 0 ? 0 : cu.Max(r => r.Score);

        // ── Trần các con số, suy từ CHÍNH LUẬT GAME ────────────────────────────────────────
        //
        // 🔧 (2026-09-29, đợt 20 — lượt soi thứ tư) Bản đầu kẹp Hits/Misses ở hằng số 500 và Score ở
        // 100.000, kèm chú thích nói "500 lần bắn trúng là bất khả thi". Đúng — nhưng đó chính là
        // vấn đề: trần lỏng gấp 60 lần thì Hits = 500, Misses = 500, Score = 100.000 VẪN ghi được
        // và vẫn làm mọi phép thống kê sau này sai, đúng thứ mà phép kẹp sinh ra để chặn.
        //
        // Nay suy từ luật: một ván nhiều nhất CardsPerRound thẻ, mất nhiều nhất Lives mạng, và mỗi
        // thẻ nhiều nhất (nền + thưởng tốc độ tối đa + thưởng chuỗi tối đa) × 2 cho thuyền vàng.
        //
        // 🔧 Đếm thẻ CHƠI ĐƯỢC, không phải tổng thẻ — cùng con số mà đường dựng ván dùng
        // (GetWordPackForPlayQuery). Dùng tổng thẻ thì bộ 60 thẻ mà chỉ 5 chơi được vẫn cho trần 20,
        // tức vẫn nhận đúng loại dữ liệu rác mà phép kẹp này sinh ra để chặn — và lại là hai nơi
        // nói hai con số cho cùng một luật.
        // pack đã nạp kèm Items (GetWithItemsAsync) nên phép đếm này không thêm lượt đi cơ sở dữ liệu.
        var tranThe = WordShooterRules.CardsPerRound(
            pack.Items.Count(i => WordShooterRules.IsPlayable(i.Prompt, i.Answer)));
        var tranDiemMotThe = (WordShooterRules.BasePoints
                              + WordShooterRules.MaxTimeBonus
                              + WordShooterRules.MaxStreakCounted * WordShooterRules.StreakBonusPerHit)
                             * WordShooterRules.GoldenMultiplier;

        // ── Tra lại nội dung thẻ trượt từ DB ────────────────────────────────────────────────
        // Distinct trước khi tra: client có thể gửi trùng Id (một thẻ rơi hai lần trong ván nếu
        // bộ nhỏ hơn số lượt sinh), và thẻ trùng sẽ hiện hai dòng y nhau ở màn hình kết thúc.
        // 🔧 (lượt soi thứ tư) Chịu được MissedItemIds = null: controller không phải [ApiController]
        // nên không có phép kiểm mô hình tự động, và một body thiếu trường sẽ để nó null ⇒ NRE ⇒ 500.
        // Take(tranThe) chặn một POST nhồi một triệu Guid: nhiều nhất cũng chỉ tranThe thẻ có thể trượt.
        var idTruot = (dto.MissedItemIds ?? new List<Guid>()).Distinct().Take(tranThe).ToHashSet();
        var truot = pack.Items
            .Where(i => idTruot.Contains(i.Id))
            .OrderBy(i => i.OrderIndex)
            .Select(i => new MissedCardDto { ItemId = i.Id, Prompt = i.Prompt, Answer = i.Answer })
            .ToList();

        var run = new WordShooterRun
        {
            UserId = command.UserId,
            WordPackId = pack.Id,
            Score = Math.Clamp(dto.Score, 0, tranThe * tranDiemMotThe),
            Hits = Math.Clamp(dto.Hits, 0, tranThe),
            Misses = Math.Clamp(dto.Misses, 0, WordShooterRules.Lives),
            MaxLevel = Math.Clamp(dto.MaxLevel, 1, WordShooterRules.MaxLevel),
            DurationSeconds = Math.Clamp(dto.DurationSeconds, 0, MaxDurationSeconds),
            IsDuel = command.IsDuel,
            MissedJson = truot.Count == 0 ? null : JsonSerializer.Serialize(truot)
        };

        await _uow.WordShooterRuns.AddAsync(run, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(command.UserId, "WordShooterRun:" + run.Id,
            $"{run.Score} điểm, {run.Hits} trúng, {run.Misses} trượt", ct);
        await _uow.SaveChangesAsync(ct);

        return Result<WordShooterRunDto>.Success(new WordShooterRunDto
        {
            Id = run.Id,
            Score = run.Score,
            Hits = run.Hits,
            Misses = run.Misses,
            MaxLevel = run.MaxLevel,
            PreviousBest = kyLucCu,
            Missed = truot
        });
    }
}
