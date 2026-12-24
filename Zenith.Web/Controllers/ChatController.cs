using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Chat.Commands;
using Zenith.Application.Features.Chat.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// Hỏi đáp RAG trên tài liệu (/chat) và khung chat dùng chung của trang Đọc + hỏi.
///
/// 🔧 (2026-11-23, đợt 43) Controller chỉ còn lo HTTP: đọc tham số, gọi handler, chọn view / JSON / khung SSE.
/// Chọn phiên, dựng phạm vi, kiểm quyền tài liệu và khoá, bật Socratic, điều phối streaming… nằm ở tầng Application
/// (GetChatPageQuery, ToggleSocraticCommand, SendMessageStreamCommandHandler.StreamEventsAsync, GetChunkEvidenceQuery).
/// Lý do: trước đợt này courseId được kiểm quyền ở controller còn documentId thì không — luật rải ở nhiều nơi là
/// luật dễ sót. Lịch sử từng quyết định giữ nguyên trong chú thích của các handler đó.
/// </summary>
public class ChatController : ZenithControllerBase
{
    private readonly GetChatPageQueryHandler _page;
    private readonly GetChatSessionsQueryHandler _getSessions;
    private readonly ToggleSocraticCommandHandler _toggleSocratic;
    private readonly SendMessageCommandHandler _send;
    private readonly SendMessageStreamCommandHandler _sendStream;
    private readonly GetDocumentChunkQueryHandler _getChunk;
    private readonly GetChunkEvidenceQueryHandler _evidence;
    private readonly GetFollowUpQuestionsQueryHandler _followUp;

    public ChatController(
        ICurrentUserService currentUser,
        IUnitOfWork uow,
        GetChatPageQueryHandler page,
        GetChatSessionsQueryHandler getSessions,
        ToggleSocraticCommandHandler toggleSocratic,
        SendMessageCommandHandler send,
        SendMessageStreamCommandHandler sendStream,
        GetDocumentChunkQueryHandler getChunk,
        GetChunkEvidenceQueryHandler evidence,
        GetFollowUpQuestionsQueryHandler followUp) : base(currentUser, uow)
    {
        _page = page;
        _getSessions = getSessions;
        _toggleSocratic = toggleSocratic;
        _send = send;
        _sendStream = sendStream;
        _getChunk = getChunk;
        _evidence = evidence;
        _followUp = followUp;
    }

    /// <summary>
    /// PHẠM VI hỏi đáp (đợt 23): một tài liệu (documentId), cả một khoá học (courseId), hoặc mọi tài liệu của mình
    /// (không tham số).
    /// </summary>
    public async Task<IActionResult> Index(Guid? sessionId = null, Guid? documentId = null, Guid? courseId = null, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var kq = await _page.HandleAsync(new GetChatPageQuery
        {
            UserId = userId, IsAdmin = IsAdmin, SessionId = sessionId, DocumentId = documentId, CourseId = courseId
        }, ct);
        if (!kq.IsSuccess || kq.Data == null)
        {
            // Message rỗng = khoá không vào được: lặng lẽ về phạm vi mặc định, không xác nhận khoá có tồn tại.
            if (!string.IsNullOrEmpty(kq.Message)) TempData["Error"] = kq.Message;
            return RedirectToAction(nameof(Index));
        }

        var trang = kq.Data;
        var model = new Models.ChatPageViewModel
        {
            Sessions = trang.Sessions,
            SessionId = trang.Current.Id,
            DocumentId = trang.Current.DocumentId,
            CourseId = trang.Current.CourseId,
            IsSocratic = trang.Current.IsSocratic,
            Scopes = trang.Scopes,
            CurrentScope = trang.CurrentScope,
            ScopeDescription = trang.ScopeDescription,
        };
        model.Panel.Messages = trang.Messages;
        model.Panel.DocTitles = trang.DocTitles;
        model.Panel.ShowDocumentNames = trang.ShowDocumentNames;
        if (trang.Greeting != null) model.Panel.Greeting = trang.Greeting;
        if (trang.InputPlaceholder != null) model.Panel.InputPlaceholder = trang.InputPlaceholder;
        return View(model);
    }

    /// <summary>Bật/tắt chế độ SOCRATIC — mở (hoặc tái dùng) một phiên riêng cho chế độ đó. Xem ToggleSocraticCommand.</summary>
    // 🆕 (2026-12-24, đợt 61) Mục phụ: ẩn khi Features:Extras tắt (404 — FeatureGateMiddleware).
    [Zenith.Web.Helpers.ExtraFeature]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSocratic(bool socratic, Guid? documentId = null, Guid? courseId = null, CancellationToken ct = default)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");

        var kq = await _toggleSocratic.HandleAsync(new ToggleSocraticCommand
        {
            UserId = userId, Socratic = socratic, DocumentId = documentId, CourseId = courseId
        }, ct);
        if (!kq.IsSuccess)
        {
            TempData["Error"] = kq.Message;
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = socratic
            ? "Đã bật chế độ Socratic — mình sẽ hỏi ngược để bạn tự tìm ra đáp án."
            : "Đã chuyển về chế độ trả lời thẳng.";
        return RedirectToAction(nameof(Index), new { sessionId = kq.Data });
    }

    [HttpPost]
    [EnableRateLimiting("ai")]   // 🆕 (2026-08-29) NF-S-05 — mỗi lượt gọi AI đều tốn tiền thật
    // 🆕 (2026-09-07, đợt 7) BẬT kiểm token chống CSRF cho endpoint JSON.
    //
    // Trước đây các endpoint POST trả JSON không có thuộc tính này, vì chúng được gọi bằng fetch — không có <form>
    // nào để đặt trường ẩn, mà mặc định ASP.NET Core chỉ đọc token từ trường form. Nay Program.cs đặt HeaderName và
    // zenithFetch trong zenith.js tự gửi kèm tiêu đề, nên rào chắn này bật được mà không phải đổi gì ở phía gọi
    // ngoài việc dùng đúng hàm bọc. Rủi ro trước khi sửa vốn thấp (cookie SameSite=Strict + đòi Content-Type JSON),
    // nhưng "thấp" không phải "không". (Bản DUY NHẤT của lời giải thích này; các action JSON khác trỏ về đây.)
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send([FromBody] SendMessageDto dto)
    {
        if (CurrentUser.UserId is not Guid userId) return Json(new { success = false, message = "Phiên đăng nhập đã hết hạn" });

        var result = await _send.HandleAsync(new SendMessageCommand { UserId = userId, Dto = dto });
        if (!result.IsSuccess)
            return Json(new { success = false, message = result.Message });

        return Json(new
        {
            success = true,
            content = result.Data!.Content,
            createdAt = result.Data.CreatedAt,
            sourceChunks = result.Data.SourceChunks
        });
    }

    /// <summary>
    /// 🆕 (2026-08-27) Endpoint STREAMING (Server-Sent Events) — câu trả lời hiện dần từng chữ.
    ///
    /// Tự đóng khung SSE thay vì trả IAsyncEnumerable cho framework: ngoài văn bản còn các sự kiện "sources" và
    /// "done". Toàn bộ điều phối nằm trong SendMessageStreamCommandHandler.StreamEventsAsync (🔧 đợt 43); ở đây
    /// chỉ tuần tự hoá từng sự kiện.
    ///
    /// ⚠️ Response.Body.FlushAsync() sau MỖI khung là bắt buộc: không flush thì ASP.NET Core gom buffer rồi gửi
    /// một lần lúc kết thúc — người dùng sẽ thấy y hệt bản không streaming.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("ai")]   // 🆕 (2026-08-29) NF-S-05 — mỗi lượt gọi AI đều tốn tiền thật
    // Kiểm token chống CSRF qua TIÊU ĐỀ (zenithFetch tự gửi) — lý do: xem action Send phía trên.
    [ValidateAntiForgeryToken]
    public async Task Stream([FromBody] SendMessageDto dto, CancellationToken ct)
    {
        Response.ContentType = "text/event-stream; charset=utf-8";
        Response.Headers["Cache-Control"] = "no-cache, no-store";
        // Tắt buffering của reverse proxy (nginx) — nếu không, nginx gom hết rồi mới trả về.
        Response.Headers["X-Accel-Buffering"] = "no";

        if (CurrentUser.UserId is not Guid userId)
        {
            await WriteSseAsync(new { type = "error", message = "Phiên đăng nhập đã hết hạn" }, ct);
            return;
        }

        try
        {
            await foreach (var suKien in _sendStream.StreamEventsAsync(new SendMessageStreamCommand { UserId = userId, Dto = dto }, ct))
                await WriteSseAsync(suKien, ct);
        }
        catch (OperationCanceledException)
        {
            // Người dùng đóng tab / rời trang giữa chừng — không còn ai để gửi, không phải lỗi.
        }
    }

    /// <summary>Ghi 1 khung SSE đúng chuẩn ("data: {json}\n\n") rồi flush ngay. camelCase cho khớp phía JavaScript.</summary>
    private async Task WriteSseAsync(object payload, CancellationToken ct)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
        });
        await Response.WriteAsync($"data: {json}\n\n", ct);
        await Response.Body.FlushAsync(ct);
    }

    public async Task<IActionResult> Sessions()
    {
        if (CurrentUser.UserId is not Guid userId) return Json(new List<object>());
        var result = await _getSessions.HandleAsync(new GetChatSessionsQuery { UserId = userId });
        return Json(result.Data ?? new List<ChatSessionDto>());
    }

    /// <summary>Thân yêu cầu của <see cref="Evidence"/>.</summary>
    public sealed class EvidenceRequest
    {
        public Guid DocumentId { get; set; }
        public int ChunkIndex { get; set; }
        /// <summary>Chữ của câu trả lời đang hiện trong bong bóng chat.</summary>
        public string? Answer { get; set; }
    }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 26) BẰNG CHỨNG cho một trích dẫn — xem GetChunkEvidenceQuery.
    /// POST thay vì GET vì phải gửi kèm chữ câu trả lời (có thể vài nghìn ký tự — quá dài cho chuỗi truy vấn).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Evidence([FromBody] EvidenceRequest? body, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Json(new { success = false, message = "Chưa đăng nhập" });
        if (body == null) return Json(new { success = false, message = "Thiếu dữ liệu" });

        var result = await _evidence.HandleAsync(new GetChunkEvidenceQuery
        {
            UserId = userId, DocumentId = body.DocumentId, ChunkIndex = body.ChunkIndex, Answer = body.Answer
        }, ct);
        if (!result.IsSuccess || result.Data == null)
            return Json(new { success = false, message = result.Message });

        var d = result.Data;
        return Json(new
        {
            success     = true,
            title       = d.Title,
            chunkIndex  = d.ChunkIndex,
            totalChunks = d.TotalChunks,
            paragraphs  = d.Paragraphs,
            evidence    = d.Evidence.Select(e => new { paragraph = e.Paragraph, text = e.Sentence, score = e.Score })
        });
    }

    /// <summary>
    /// 🆕 (2026-09-01, đợt 2) Nguyên văn một đoạn tài liệu — bấm chip "Đoạn #3" dưới câu trả lời để tự kiểm chứng.
    /// Quyền sở hữu kiểm trong GetDocumentChunkQueryHandler — bắt buộc, vì documentId nằm lộ thiên trong HTML.
    /// </summary>
    public async Task<IActionResult> Source(Guid documentId, int chunkIndex)
    {
        if (CurrentUser.UserId is not Guid userId) return Json(new { success = false, message = "Chưa đăng nhập" });

        var result = await _getChunk.HandleAsync(new GetDocumentChunkQuery
        {
            UserId = userId, DocumentId = documentId, ChunkIndex = chunkIndex
        });
        if (!result.IsSuccess || result.Data == null)
            return Json(new { success = false, message = result.Message });

        return Json(new
        {
            success     = true,
            content     = result.Data.Content,
            title       = result.Data.DocumentTitle,
            chunkIndex  = result.Data.ChunkIndex,
            totalChunks = result.Data.TotalChunks
        });
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Ba câu hỏi tiếp theo cho cuộc trao đổi vừa xong. Client gọi SAU khi câu trả lời hiện
    /// xong nên độ trễ không nằm trên đường chờ. Luôn trả 200 kèm danh sách có thể rỗng — tính năng phụ trợ, một
    /// thông báo đỏ ngay sau câu trả lời thành công sẽ khiến người dùng tưởng câu trả lời có vấn đề.
    ///
    /// 🔧 (2026-11-25, đợt 45) GET → POST + [ValidateAntiForgeryToken]. Mỗi lần gọi là một lần gọi mô hình AI và tiêu
    /// một lượt hạn mức AI trong ngày của người học. Ở dạng GET, bất kỳ trang lạ nào cũng tiêu được hạn mức đó thay họ
    /// bằng một thẻ &lt;img src="/chat/suggestions?sessionId=…"&gt; (trình duyệt gửi kèm cookie đăng nhập), và trình duyệt
    /// được phép tự gọi lại GET (tải trước, khôi phục tab). Thao tác TỐN TÀI NGUYÊN không được nằm sau một GET.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Suggestions(Guid sessionId)
    {
        if (CurrentUser.UserId is not Guid userId) return Json(new { questions = Array.Empty<string>() });
        var result = await _followUp.HandleAsync(new GetFollowUpQuestionsQuery { UserId = userId, SessionId = sessionId });
        return Json(new { questions = result.Data ?? new List<string>() });
    }
}
