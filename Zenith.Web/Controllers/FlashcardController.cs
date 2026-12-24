using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.DTOs.Document;
using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Application.Features.Flashcards.Commands;
using Zenith.Application.Features.Flashcards.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

public class FlashcardController : ZenithControllerBase
{
    private readonly GetFlashcardsQueryHandler        _getAll;
    private readonly GetDueFlashcardQueryHandler      _getDue;
    private readonly GenerateFlashcardsCommandHandler _generate;
    private readonly RateFlashcardCommandHandler      _rate;
    private readonly GetDocumentsQueryHandler         _getDocs;
    // 🆕 (2026-09-03, đợt 5) Xuất bộ thẻ sang định dạng Anki nhập được.
    private readonly Zenith.Application.Features.Export.Queries.ExportFlashcardsQueryHandler _exportCards;
    // 🆕 (2026-12-11, đợt 53) Trạng thái mô hình trí nhớ riêng — ô "Nhịp quên của bạn".
    private readonly GetFsrsStatusQueryHandler _fsrsStatus;

    public FlashcardController(
        ICurrentUserService currentUser,
        IUnitOfWork uow,
        GetFlashcardsQueryHandler getAll,
        GetDueFlashcardQueryHandler getDue,
        GenerateFlashcardsCommandHandler generate,
        RateFlashcardCommandHandler rate,
        GetDocumentsQueryHandler getDocs,
        Zenith.Application.Features.Export.Queries.ExportFlashcardsQueryHandler exportCards,
        GetFsrsStatusQueryHandler fsrsStatus) : base(currentUser, uow)
    {
        _getAll = getAll; _getDue = getDue; _generate = generate; _rate = rate; _getDocs = getDocs;
        _exportCards = exportCards; _fsrsStatus = fsrsStatus;
    }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Tải bộ thẻ về dạng tệp Anki nhập được.
    ///
    /// GET vì đây là thao tác CHỈ ĐỌC — không ghi cơ sở dữ liệu, không gọi mô hình, không tốn
    /// hạn mức. Nhờ vậy người dùng lưu được liên kết và mở được ở tab mới.
    /// </summary>
    // 🆕 (2026-12-24, đợt 61) Mục phụ: ẩn khi Features:Extras tắt (404 — FeatureGateMiddleware).
    [Zenith.Web.Helpers.ExtraFeature]
    public async Task<IActionResult> Export(Guid? documentId = null)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _exportCards.HandleAsync(
            new Zenith.Application.Features.Export.Queries.ExportFlashcardsQuery
            {
                UserId     = userId.Value,
                DocumentId = documentId
            });

        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Index");
        }

        // BOM UTF-8 tường minh: thiếu nó thì một số công cụ (Excel, và Anki trên vài bản
        // Windows) mở tệp bằng bảng mã hệ thống và toàn bộ tiếng Việt có dấu thành ký tự rác —
        // lỗi kinh điển khi xuất dữ liệu tiếng Việt.
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(System.Text.Encoding.UTF8.GetBytes(result.Data.Content))
            .ToArray();

        return File(bytes, result.Data.ContentType, result.Data.FileName);
    }

    /// <summary>
    /// 🔧 (2026-09-07, đợt 7) NHẬN documentId.
    ///
    /// Nút "Tạo Flashcard" ở danh sách tài liệu vẫn luôn trỏ tới
    /// <c>/flashcard?documentId={id}</c>, nhưng action này KHÔNG có tham số nào nên model
    /// binding vứt nó đi im lặng. Người dùng bấm một nút ghi rõ "tạo thẻ từ tài liệu này"
    /// rồi bị thả vào danh sách chung với hộp thoại đóng, phải tự bấm "+ Tạo flashcard" và
    /// chọn lại đúng tài liệu vừa bấm. Nút anh em ngay cạnh (/quiz/create?documentId=)
    /// làm đúng từ đầu, nên sự khác biệt càng khó hiểu.
    ///
    /// Phát hiện bằng route_check.py sau khi bổ sung phần kiểm THAM SỐ TRUY VẤN — trước
    /// đó công cụ chỉ so tên controller/action và cắt bỏ chuỗi truy vấn.
    /// </summary>
    public async Task<IActionResult> Index(Guid? documentId = null)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var result = await _getAll.HandleAsync(new GetFlashcardsQuery { UserId = userId.Value });

        // 🔧 (2026-08-25) Trước đây không set → picker "tạo flashcard từ tài liệu" trong
        // Index.cshtml luôn rỗng dù user đã có tài liệu.
        var docs = await _getDocs.HandleAsync(new GetDocumentsQuery { UserId = userId.Value });
        ViewBag.Documents = docs.Data ?? new List<DocumentDto>();

        // Chỉ nhận tài liệu THẬT SỰ THUỘC VỀ người dùng này. documentId đến từ thanh địa
        // chỉ nên không tin được; đối chiếu với danh sách vừa đọc là đủ và không tốn thêm
        // lượt đi cơ sở dữ liệu nào. Id lạ ⇒ coi như không truyền, thay vì báo lỗi cho một
        // thao tác vốn chỉ là "mở sẵn hộp thoại".
        ViewBag.PreselectDocumentId =
            documentId.HasValue && (docs.Data ?? new List<DocumentDto>()).Any(d => d.Id == documentId.Value)
                ? documentId.Value
                : (Guid?)null;

        // 🆕 (đợt 53) Chỉ hỏi khi người học đã có thẻ — trang rỗng thì ô này không có gì để nói, chỉ tốn hai truy vấn.
        if (result.Data is { Count: > 0 })
            ViewBag.FsrsStatus = await _fsrsStatus.HandleAsync(new GetFsrsStatusQuery { UserId = userId.Value });

        return View(result.Data ?? new List<FlashcardDto>());
    }

    [HttpPost]
    [EnableRateLimiting("ai")]   // 🆕 (2026-08-29) NF-S-05
    // 🔧 (2026-09-03) [ValidateAntiForgeryToken] — chống CSRF.
    // View đã phát token (tag helper form tự chèn) nhưng máy chủ KHÔNG kiểm thì token đó vô
    // nghĩa: một trang bất kỳ có thể dựng form POST tới đây và trình duyệt vẫn gửi kèm
    // cookie đăng nhập. Các action ghi khác (Next, Retry, MistakeCards, Profile.Update,
    // Document.Read/SelectionCards) đều đã kiểm — đây là những chỗ còn sót.
    [ValidateAntiForgeryToken]
    // 🔧 (2026-09-18) Nhận CancellationToken — xem ghi chú cùng ngày ở QuizController.Generate.
    public async Task<IActionResult> Generate(GenerateFlashcardsDto dto, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var result = await _generate.HandleAsync(new GenerateFlashcardsCommand { UserId = userId.Value, Dto = dto }, ct);
        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;
        return RedirectToAction("Index");
    }

    // 🔧 (2026-08-25) Trước đây: không set ViewBag.Remaining/TotalSession (progress bar luôn
    // trống), và khi hết thẻ cần ôn (result.Data == null) vẫn `return View(null)` vào 1 trang
    // có @model FlashcardDto KHÔNG nullable → NullReferenceException ngay ở @Model.Front.
    // Giờ redirect sang Complete khi hết thẻ; Remaining lấy từ CountDueAsync thật; TotalSession
    // (baseline đầu phiên) được JS phía client tự quản lý qua sessionStorage (xem Review.cshtml)
    // vì flow là full-page-reload từng thẻ, không phải SPA.
    public async Task<IActionResult> Review()
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _getDue.HandleAsync(new GetDueFlashcardQuery { UserId = userId.Value });
        if (result.Data == null) return RedirectToAction("Complete");

        ViewBag.Remaining = await Uow.Flashcards.CountDueAsync(userId.Value);
        return View(result.Data);
    }

    [HttpPost]
    // Kiểm token chống CSRF qua TIÊU ĐỀ (zenithFetch tự gửi) — lý do: xem ChatController.Send.
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Rate([FromBody] RateFlashcardDto dto)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false });
        var result = await _rate.HandleAsync(new RateFlashcardCommand { UserId = userId.Value, Dto = dto });

        // remaining: cho client biết còn thẻ nào cần ôn tiếp không, để tự điều hướng
        // /flashcard/review (còn) hay /flashcard/complete (hết) — xem rateCard() trong Review.cshtml.
        var remaining = result.IsSuccess ? await Uow.Flashcards.CountDueAsync(userId.Value) : 0;
        return Json(new { success = result.IsSuccess, data = result.Data, remaining });
    }

    public async Task<IActionResult> Complete(int total = 0, int again = 0)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        ViewBag.TotalReviewed = total;
        ViewBag.AgainCount = again;

        var allResult = await _getAll.HandleAsync(new GetFlashcardsQuery { UserId = userId.Value });
        var next = allResult.Data?.Where(c => c.NextReviewAt > DateTime.UtcNow).OrderBy(c => c.NextReviewAt).FirstOrDefault();
        if (next != null) ViewBag.NextDueDate = next.NextReviewAt;

        return View();
    }
}
