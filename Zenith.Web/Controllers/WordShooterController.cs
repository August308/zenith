using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.DTOs.WordShooter;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Application.Features.WordShooter.Commands;
using Zenith.Application.Features.WordShooter.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Game "BẮN CHỮ" — typing shooter học từ tài liệu.
///
/// Xem WordShooterRules để biết game này luyện gì (và KHÔNG luyện gì), và
/// ReviewMissedCardsCommandHandler để biết nó nối vào lịch ôn FSRS ở đâu.
///
/// ━━ VÌ SAO MÀN HÌNH CHƠI LÀ MỘT ACTION RIÊNG, KHÔNG PHẢI MODAL ━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Game cần toàn bộ chiều cao màn hình và cần bắt mọi phím gõ. Trong modal thì thanh điều hướng
/// vẫn nhận phím (gõ "/" mở ô tìm kiếm ⌘K giữa lúc đang bắn), và chiều cao còn lại quá thấp để
/// vật thể rơi có nghĩa.
/// </summary>
// 🆕 (2026-12-13, đợt 54) Thuộc nhóm game/động lực: công tắc Features:Gamification tắt ⇒ 404 (FeatureGateMiddleware).
[Zenith.Web.Helpers.GamificationFeature]
public class WordShooterController : ZenithControllerBase
{
    private readonly GetWordPacksQueryHandler _getPacks;
    private readonly GetWordPackForPlayQueryHandler _getPlay;
    private readonly GenerateWordPackCommandHandler _generate;
    private readonly SaveWordShooterRunCommandHandler _saveRun;
    private readonly ReviewMissedCardsCommandHandler _review;
    private readonly GetDocumentsQueryHandler _getDocs;

    public WordShooterController(
        ICurrentUserService currentUser,
        IUnitOfWork uow,
        GetWordPacksQueryHandler getPacks,
        GetWordPackForPlayQueryHandler getPlay,
        GenerateWordPackCommandHandler generate,
        SaveWordShooterRunCommandHandler saveRun,
        ReviewMissedCardsCommandHandler review,
        GetDocumentsQueryHandler getDocs) : base(currentUser, uow)
    {
        _getPacks = getPacks;
        _getPlay = getPlay;
        _generate = generate;
        _saveRun = saveRun;
        _review = review;
        _getDocs = getDocs;
    }

    /// <summary>Danh sách bộ thẻ + ô sinh bộ mới.</summary>
    public async Task<IActionResult> Index(CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var packs = await _getPacks.HandleAsync(new GetWordPacksQuery { UserId = userId }, ct);
        var docs = await _getDocs.HandleAsync(new GetDocumentsQuery { UserId = userId }, ct);

        ViewBag.Documents = docs.Data ?? new List<Zenith.Application.Common.DTOs.Document.DocumentDto>();
        return View(packs.Data ?? new List<WordPackDto>());
    }

    /// <summary>
    /// Sinh bộ thẻ mới. Giới hạn nhịp "ai" — cùng nhóm với các đường gọi AI khác, vì mỗi lượt là
    /// một lần gọi có tiền.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("ai")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(GenerateWordPackDto dto, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var kq = await _generate.HandleAsync(new GenerateWordPackCommand { UserId = userId, Dto = dto }, ct);
        TempData[kq.IsSuccess ? "Success" : "Error"] = kq.IsSuccess
            ? $"Đã tạo bộ \"{kq.Data!.Name}\" — {kq.Data.LoaiBoText}."
            : kq.Message;

        return RedirectToAction("Index");
    }

    /// <summary>Màn hình chơi một mình.</summary>
    public async Task<IActionResult> Play(Guid id, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        // Hạt giống ngẫu nhiên mỗi lần vào: ván solo KHÔNG cần tất định, và dùng hạt giống cố định
        // thì thứ tự thẻ y nhau mọi lần chơi — người học nhớ theo thứ tự thay vì nhớ nội dung.
        var kq = await _getPlay.HandleAsync(new GetWordPackForPlayQuery
        {
            UserId = userId, PackId = id, Seed = Random.Shared.Next()
        }, ct);

        if (!kq.IsSuccess || kq.Data == null)
        {
            TempData["Error"] = kq.Message;
            return RedirectToAction("Index");
        }

        return View(kq.Data);
    }

    /// <summary>
    /// Lưu kết quả ván solo. Trả JSON vì được gọi từ trong game qua zenithFetch.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRun([FromBody] SaveWordShooterRunDto dto, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();

        // 🔧 (2026-09-29, đợt 20 — lượt soi thứ tư) Controller này KHÔNG phải [ApiController], nên
        // KHÔNG có phép kiểm mô hình tự động trả 400. Body rỗng hay `null` sẽ để dto null, và handler
        // đọc dto.PackId là NullReferenceException ⇒ trang 500 thay vì một câu lỗi đọc được.
        if (dto == null) return Json(new { success = false, message = "Dữ liệu gửi lên không hợp lệ." });

        var kq = await _saveRun.HandleAsync(
            new SaveWordShooterRunCommand { UserId = userId, Dto = dto, IsDuel = false }, ct);

        return Json(new { success = kq.IsSuccess, message = kq.Message, data = kq.Data });
    }

    /// <summary>Đưa các thẻ bắn trượt đã chọn vào lịch ôn FSRS.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewMissed([FromBody] ReviewMissedDto dto, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();
        if (dto == null) return Json(new { success = false, message = "Dữ liệu gửi lên không hợp lệ." });

        var kq = await _review.HandleAsync(new ReviewMissedCardsCommand { UserId = userId, Dto = dto }, ct);
        return Json(new { success = kq.IsSuccess, message = kq.Message, data = kq.Data });
    }

    /// <summary>
    /// Ẩn một bộ thẻ. ẨN chứ không xoá cứng — lịch sử ván chơi trỏ về bộ này bằng khoá ngoại
    /// Restrict, nên xoá cứng sẽ bị cơ sở dữ liệu chặn (và đúng ra là phải chặn: đó là dữ liệu
    /// học tập, xem migration 20260929000000_WordShooter).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Hide(Guid id, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var pack = await Uow.WordPacks.GetByIdAsync(id, ct);
        if (pack == null || pack.UserId != userId)
        {
            TempData["Error"] = "Bộ thẻ không tồn tại.";
            return RedirectToAction("Index");
        }

        pack.IsActive = false;
        await Uow.WordPacks.UpdateAsync(pack, ct);
        await Uow.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã ẩn bộ \"{pack.Name}\".";
        return RedirectToAction("Index");
    }

    /// <summary>Màn hình đấu tay đôi. Toàn bộ ván chạy qua WordShooterHub — xem chú thích ở đó.</summary>
    public async Task<IActionResult> Duel(string? code = null, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var packs = await _getPacks.HandleAsync(new GetWordPacksQuery { UserId = userId }, ct);

        // Chuẩn hoá mã bằng CHÍNH hàm mà hub dùng, không tự cắt chuỗi ở đây: lệch một phép chuẩn
        // hoá là người dùng dán mã có khoảng trắng vào thì trang báo phòng không tồn tại.
        ViewBag.Code = Zenith.Application.Features.Quizzes.DuelRules.Normalize(code);

        // Chỉ bộ ĐỦ THẺ mới mở phòng được — hub kiểm lại, đây chỉ để không hiện lựa chọn vô dụng.
        return View((packs.Data ?? new List<WordPackDto>()).Where(p => p.Playable).ToList());
    }
}
