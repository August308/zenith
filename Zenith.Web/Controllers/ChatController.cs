using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Chat.Commands;
using Zenith.Application.Features.Chat.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🔧 (2026-08-25) Viết lại toàn bộ — bản cũ: Index() luôn trả Sessions/Messages rỗng và tự bịa
/// SessionId mới mỗi lần load trang (không khớp DB); Send() luôn trả cứng
/// {success:false, message:"RAG Chat cần Gemini API key và Qdrant"} bất kể config; Sessions()
/// luôn trả mảng rỗng. Giờ gọi đúng các handler thật (SendMessageCommand, GetChatHistoryQuery,
/// GetChatSessionsQuery, GetOrCreateChatSessionQuery).
/// </summary>
public class ChatController : ZenithControllerBase
{
    private readonly GetOrCreateChatSessionQueryHandler _getOrCreateSession;
    private readonly GetChatSessionsQueryHandler _getSessions;
    private readonly GetChatHistoryQueryHandler _getHistory;
    private readonly SendMessageCommandHandler _send;
    // 🆕 (2026-08-27) Đường streaming — KHÔNG thay thế _send: _send vẫn phục vụ /chat/send làm
    // phương án dự phòng khi trình duyệt/proxy chặn SSE.
    private readonly SendMessageStreamCommandHandler _sendStream;
    // 🆕 (2026-09-01, đợt 2) Tra nội dung đoạn tài liệu cho chip nguồn bấm được.
    private readonly GetDocumentChunkQueryHandler _getChunk;
    // 🆕 (2026-09-02, đợt 4) Gợi ý 3 câu hỏi tiếp theo sau mỗi câu trả lời.
    private readonly GetFollowUpQuestionsQueryHandler _followUp;
    private readonly ILogger<ChatController> _logger;

    public ChatController(
        ICurrentUserService currentUser,
        IUnitOfWork uow,
        GetOrCreateChatSessionQueryHandler getOrCreateSession,
        GetChatSessionsQueryHandler getSessions,
        GetChatHistoryQueryHandler getHistory,
        SendMessageCommandHandler send,
        SendMessageStreamCommandHandler sendStream,
        GetDocumentChunkQueryHandler getChunk,
        GetFollowUpQuestionsQueryHandler followUp,
        ILogger<ChatController> logger) : base(currentUser, uow)
    {
        _getOrCreateSession = getOrCreateSession;
        _getSessions = getSessions;
        _getHistory = getHistory;
        _send = send;
        _sendStream = sendStream;
        _getChunk = getChunk;
        _followUp = followUp;
        _logger = logger;
    }

    /// <summary>
    /// 🔧 (2026-10-07, đợt 23) Thêm PHẠM VI hỏi đáp: một tài liệu (documentId), cả một khoá học
    /// (courseId), hoặc mọi tài liệu của mình (không tham số). Trước đây chỉ có hai trường hợp đầu
    /// và cuối, và trường hợp cuối bị giao diện gọi là "Chat tổng quát với AI" — trong khi thật ra
    /// nó vẫn truy hồi trên mọi tài liệu của người hỏi. Tính năng có sẵn mà không ai biết.
    /// </summary>
    public async Task<IActionResult> Index(Guid? sessionId = null, Guid? documentId = null, Guid? courseId = null)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var sessionsResult = await _getSessions.HandleAsync(new GetChatSessionsQuery { UserId = userId.Value });
        var sessions = sessionsResult.Data ?? new List<ChatSessionDto>();

        // Nếu chưa chọn session cụ thể: dùng session gần nhất trùng PHẠM VI (nếu có),
        // hoặc GetOrCreate một session mới/hiện có cho phạm vi đó.
        ChatSessionDto? current = sessionId.HasValue
            ? sessions.FirstOrDefault(s => s.Id == sessionId.Value)
            // 🔧 (2026-09-04) Đường này cũng phải LỌC phiên Socratic.
            //
            // Bản hôm qua chỉ bịt đường phụ (GetOrCreateSessionAsync), nhưng đây mới là đường
            // chạy THƯỜNG XUYÊN NHẤT: mở /chat không kèm sessionId. Người học bật Socratic,
            // chat vài câu, hôm sau mở /chat ⇒ phiên Socratic có LastActiveAt mới nhất ⇒ mở
            // lại đúng phiên hỏi ngược mà họ không chọn lần này. Đúng triệu chứng mà bản sửa
            // hôm qua tuyên bố đã chữa — hai nơi đang mâu thuẫn nhau.
            //
            // Muốn quay lại phiên Socratic thì bấm vào nó trong danh sách bên trái (đường đó
            // có sessionId nên vẫn mở đúng), hoặc bấm lại công tắc.
            //
            // 🔧 (2026-10-07, đợt 23) So CẢ CourseId. Phiên khoá học có DocumentId = null nên nếu
            // chỉ so DocumentId thì mở /chat trần sẽ nhặt nhầm phiên khoá học gần nhất.
            : sessions.FirstOrDefault(s => s.DocumentId == documentId
                                           && s.CourseId == (documentId.HasValue ? null : courseId)
                                           && !s.IsSocratic);

        if (current == null)
        {
            if (!documentId.HasValue && courseId is Guid maKhoa)
            {
                // Quyền vào khoá kiểm Ở ĐÂY, trước khi tạo phiên: courseId nằm lộ thiên trên URL.
                // Không có quyền ⇒ lặng lẽ về phạm vi mặc định, không xác nhận khoá có tồn tại.
                var khoa = await Uow.Courses.GetByIdAsync(maKhoa);
                if (khoa == null || !await Zenith.Application.Features.Courses.CourseRules.CanOpenCourseAsync(Uow, maKhoa, userId.Value))
                    return RedirectToAction("Index");

                var phienKhoa = await Uow.Chats.GetOrCreateCourseSessionAsync(userId.Value, maKhoa, khoa.Title);
                await Uow.SaveChangesAsync();
                current = new ChatSessionDto
                {
                    Id = phienKhoa.Id, Title = phienKhoa.Title, CourseId = maKhoa, CourseTitle = khoa.Title,
                    TotalMessages = phienKhoa.TotalMessages, LastActiveAt = phienKhoa.LastActiveAt,
                    IsSocratic = phienKhoa.IsSocratic, CreatedAt = phienKhoa.CreatedAt
                };
            }
            else
            {
                var createResult = await _getOrCreateSession.HandleAsync(new GetOrCreateChatSessionQuery { UserId = userId.Value, DocumentId = documentId });
                if (!createResult.IsSuccess) return RedirectToAction("Login", "Auth");
                current = createResult.Data!;
            }
            sessions.Insert(0, current);
        }

        var historyResult = await _getHistory.HandleAsync(new GetChatHistoryQuery { SessionId = current.Id, UserId = userId.Value });
        var messages = historyResult.Data ?? new List<ChatMessageDto>();

        var model = new Zenith.Web.Models.ChatPageViewModel
        {
            Sessions = sessions,
            SessionId = current.Id,
            DocumentId = current.DocumentId,
            CourseId = current.CourseId,
            // 🆕 (2026-09-03, đợt 5) Chế độ Socratic của phiên đang mở.
            IsSocratic = current.IsSocratic
        };
        await DungPhamViAsync(model, current, userId.Value);
        model.Panel.Messages = messages;
        return View(model);
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Dựng ô chọn PHẠM VI và bảng tên tài liệu cho chip nguồn.
    ///
    /// Ba nhóm lựa chọn: mọi tài liệu của tôi · từng tài liệu đã sẵn sàng · từng khoá học vào được
    /// (Admin thấy mọi khoá; sinh viên thấy khoá đã ghi danh và đã phát hành). Tài liệu khoá học
    /// của người khác KHÔNG nằm trong nhóm "từng tài liệu" — chúng thuộc về phạm vi khoá.
    /// </summary>
    private async Task DungPhamViAsync(Zenith.Web.Models.ChatPageViewModel model, ChatSessionDto current, Guid userId)
    {
        const string NhomChung = "";
        const string NhomTaiLieu = "Một tài liệu";
        const string NhomKhoa = "Cả khoá học";
        var sanSang = Zenith.Domain.Enums.DocumentStatus.Ready;

        var cuaToi = (await Uow.Documents.FindAsync(d => d.UserId == userId && d.Status == sanSang))
            .OrderByDescending(d => d.CreatedAt).ToList();

        List<Zenith.Domain.Entities.Course> khoaVaoDuoc;
        if (IsAdmin)
        {
            khoaVaoDuoc = (await Uow.Courses.GetAllAsync()).ToList();
        }
        else
        {
            var maGhiDanh = (await Uow.Enrollments.FindAsync(e => e.UserId == userId)).Select(e => e.CourseId).Distinct().ToList();
            khoaVaoDuoc = maGhiDanh.Count == 0
                ? new List<Zenith.Domain.Entities.Course>()
                : (await Uow.Courses.FindAsync(c => maGhiDanh.Contains(c.Id) && c.IsPublished)).ToList();
        }
        var maKhoa = khoaVaoDuoc.Select(c => c.Id).ToList();
        var cuaKhoa = maKhoa.Count == 0
            ? new List<Zenith.Domain.Entities.Document>()
            : (await Uow.Documents.FindAsync(d => d.CourseId != null && maKhoa.Contains(d.CourseId.Value) && d.Status == sanSang)).ToList();
        var soTaiLieuTheoKhoa = cuaKhoa.GroupBy(d => d.CourseId!.Value).ToDictionary(g => g.Key, g => g.Count());

        model.Scopes.Add(new("all", $"Mọi tài liệu của tôi ({cuaToi.Count})", NhomChung));
        foreach (var d in cuaToi)
            model.Scopes.Add(new("doc:" + d.Id, d.Title, NhomTaiLieu));
        foreach (var c in khoaVaoDuoc.OrderBy(c => c.Title))
            model.Scopes.Add(new("course:" + c.Id, $"{c.Title} ({soTaiLieuTheoKhoa.GetValueOrDefault(c.Id)} tài liệu)", NhomKhoa));

        // Tên tài liệu cho chip nguồn: gộp cả hai nguồn, tài liệu của tôi ghi sau để thắng khi trùng mã.
        foreach (var d in cuaKhoa) model.Panel.DocTitles[d.Id] = d.Title;
        foreach (var d in cuaToi) model.Panel.DocTitles[d.Id] = d.Title;

        if (current.DocumentId is Guid maTaiLieu)
        {
            model.CurrentScope = "doc:" + maTaiLieu;
            // Tài liệu đang mở có thể KHÔNG nằm trong danh sách (tài liệu khoá học mở từ trang
            // khoá, hoặc tài liệu chưa xử lý xong) — thêm một mục để ô chọn không hiện sai giá trị.
            if (model.Scopes.All(o => o.Value != model.CurrentScope))
                model.Scopes.Add(new(model.CurrentScope, current.DocumentTitle ?? "Tài liệu đang mở", NhomTaiLieu));
            model.ScopeDescription = "Đang hỏi trên một tài liệu: " + (current.DocumentTitle ?? "tài liệu đang mở");
            model.Panel.ShowDocumentNames = false;
        }
        else if (current.CourseId is Guid maKhoaDangMo)
        {
            model.CurrentScope = "course:" + maKhoaDangMo;
            if (model.Scopes.All(o => o.Value != model.CurrentScope))
                model.Scopes.Add(new(model.CurrentScope, current.CourseTitle ?? "Khoá học đang mở", NhomKhoa));
            var soTl = soTaiLieuTheoKhoa.GetValueOrDefault(maKhoaDangMo);
            model.ScopeDescription = $"Đang hỏi trên cả khoá học: {current.CourseTitle} — {soTl} tài liệu đã sẵn sàng";
            model.Panel.ShowDocumentNames = true;
            model.Panel.Greeting = soTl == 0
                ? "Khoá học này chưa có tài liệu nào ở trạng thái Sẵn sàng, nên mình chưa có gì để tra. Bạn quay lại khi khoá có tài liệu nhé."
                : $"Mình sẽ tra trong cả {soTl} tài liệu của khoá \"{current.CourseTitle}\" và ghi rõ mỗi ý lấy từ tài liệu nào.";
            model.Panel.InputPlaceholder = "Hỏi về nội dung của cả khoá học...";
        }
        else
        {
            model.CurrentScope = "all";
            model.ScopeDescription = cuaToi.Count == 0
                ? "Bạn chưa có tài liệu nào sẵn sàng — tải một tài liệu lên để bắt đầu hỏi"
                : $"Đang hỏi trên mọi tài liệu của bạn ({cuaToi.Count})";
            model.Panel.ShowDocumentNames = true;
            if (cuaToi.Count > 1)
                model.Panel.Greeting = $"Mình sẽ tra trong cả {cuaToi.Count} tài liệu của bạn và ghi rõ mỗi ý lấy từ tài liệu nào. Muốn hỏi sâu một tài liệu, chọn nó ở ô Phạm vi phía trên.";
            else if (cuaToi.Count == 0)
                model.Panel.Greeting = "Bạn chưa có tài liệu nào ở trạng thái Sẵn sàng. Hãy vào trang Tài liệu để tải lên — mình chỉ trả lời dựa trên tài liệu của bạn, không bịa từ kiến thức bên ngoài.";
        }
    }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Bật/tắt chế độ SOCRATIC cho phiên hội thoại đang mở.
    ///
    /// ━━ VÌ SAO ĐỔI CHẾ ĐỘ LẠI MỞ PHIÊN MỚI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bật/tắt GIỮA CHỪNG một cuộc hội thoại tạo ra thứ tệ nhất của cả hai kiểu: nửa đầu úp
    /// mở dẫn dắt, nửa sau đưa thẳng đáp án, và người học không hiểu vì sao trợ lý đổi tính.
    /// Tệ hơn nữa, ConversationMemory sẽ nạp lại lịch sử của nửa trước làm ngữ cảnh cho nửa
    /// sau, nên mô hình nhận được hai lời dặn mâu thuẫn nhau.
    ///
    /// Mở phiên mới với chế độ đã chọn thì mỗi cuộc hội thoại có đúng một tính cách từ đầu
    /// tới cuối. Phiên cũ vẫn còn nguyên trong danh sách bên trái, không mất gì.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSocratic(bool socratic, Guid? documentId = null, Guid? courseId = null)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        // 🆕 (2026-10-07, đợt 23) Giữ nguyên PHẠM VI khi đổi chế độ: đang hỏi cả khoá học mà bật
        // Socratic thì phiên mới vẫn phải là phiên của khoá đó. Một trong hai, tài liệu ưu tiên;
        // và quyền vào khoá kiểm lại vì courseId đến từ một trường ẩn trong form.
        if (documentId.HasValue) courseId = null;
        if (courseId is Guid khoaXin
            && !await Zenith.Application.Features.Courses.CourseRules.CanOpenCourseAsync(Uow, khoaXin, userId.Value))
            courseId = null;

        // 🔧 (2026-09-03) TÁI DÙNG phiên rỗng cùng chế độ thay vì luôn tạo mới.
        //
        // Bản đầu luôn AddAsync. Người học bấm qua bấm lại công tắc 10 lần là 10 phiên rỗng
        // nằm trong danh sách bên trái — đây lại là đường ghi cơ sở dữ liệu RẺ NHẤT của cả
        // ứng dụng và không có hạn mức nào chặn. Tìm lại phiên rỗng (chưa có tin nhắn nào)
        // cùng (tài liệu, chế độ) thì bấm bao nhiêu lần cũng chỉ có một phiên.
        var daCo = (await Uow.Chats.FindAsync(s =>
                s.UserId == userId.Value
                && s.DocumentId == documentId
                && s.CourseId == courseId
                && s.IsSocratic == socratic
                && s.TotalMessages == 0))
            .OrderByDescending(s => s.LastActiveAt ?? s.CreatedAt)
            .FirstOrDefault();

        Guid phienId;
        if (daCo != null)
        {
            phienId = daCo.Id;

            // 🔧 (2026-09-04) Tái dùng phiên cũ thì PHẢI làm mới LastActiveAt.
            //
            // Nhánh tạo mới đã đặt LastActiveAt với đúng lý do "người học vừa bật chế độ xong
            // lại thấy phiên của mình nằm cuối sidebar". Nhánh tái dùng thì tái tạo y hệt
            // triệu chứng đó: bật Socratic tuần trước rồi không chat gì ⇒ phiên rỗng mang
            // LastActiveAt của tuần trước ⇒ hôm nay bấm lại vẫn nằm dưới cả chục phiên mới hơn,
            // người dùng tưởng nút không ăn.
            //
            // daCo đến từ FindAsync (AsNoTracking) nên không ghi thẳng được — phải nạp lại
            // bằng GetByIdAsync để EF theo dõi thực thể.
            var deTheoDoi = await Uow.Chats.GetByIdAsync(daCo.Id);
            if (deTheoDoi != null)
            {
                deTheoDoi.LastActiveAt = DateTime.UtcNow;
                await Uow.SaveChangesAsync();
            }
        }
        else
        {
            var phien = new Zenith.Domain.Entities.ChatSession
            {
                UserId     = userId.Value,
                DocumentId = documentId,
                CourseId   = courseId,
                Title      = socratic ? "Học kiểu Socratic" : Zenith.Application.Features.Chat.ChatTitle.Default,
                IsSocratic = socratic,

                // 🔧 (2026-09-03) PHẢI đặt LastActiveAt. Để null thì SQL Server đẩy phiên mới
                // xuống CUỐI danh sách khi sắp giảm dần, và người học vừa bật chế độ xong lại
                // thấy phiên của mình nằm dưới cả những phiên từ tuần trước.
                LastActiveAt = DateTime.UtcNow
            };

            await Uow.Chats.AddAsync(phien);
            await Uow.SaveChangesAsync();
            phienId = phien.Id;
        }

        TempData["Success"] = socratic
            ? "Đã bật chế độ Socratic — mình sẽ hỏi ngược để bạn tự tìm ra đáp án."
            : "Đã chuyển về chế độ trả lời thẳng.";

        return RedirectToAction("Index", new { sessionId = phienId });
    }

    [HttpPost]
    [EnableRateLimiting("ai")]   // 🆕 (2026-08-29) NF-S-05 — mỗi lượt gọi AI đều tốn tiền thật
    // 🆕 (2026-09-07, đợt 7) BẬT kiểm token chống CSRF cho endpoint JSON.
    //
    // Trước đây các endpoint POST trả JSON không có thuộc tính này, vì chúng được gọi
    // bằng fetch — không có <form> nào để đặt trường ẩn, mà mặc định ASP.NET Core chỉ
    // đọc token từ trường form. Nay Program.cs đặt HeaderName và zenithFetch trong
    // zenith.js tự gửi kèm tiêu đề, nên rào chắn này bật được mà không phải đổi gì ở
    // phía gọi ngoài việc dùng đúng hàm bọc.
    //
    // Rủi ro trước khi sửa vốn thấp (cookie SameSite=Strict + đòi Content-Type JSON),
    // nhưng "thấp" không phải "không".
    //
    // (Đây là bản DUY NHẤT của lời giải thích này. Trước đợt 22 nó bị chép nguyên văn ở bốn
    // action; các action JSON khác chỉ trỏ về đây.)
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send([FromBody] SendMessageDto dto)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Phiên đăng nhập đã hết hạn" });

        var result = await _send.HandleAsync(new SendMessageCommand { UserId = userId.Value, Dto = dto });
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
    /// Vì sao tự đóng khung SSE thay vì trả IAsyncEnumerable cho framework lo: cần gửi thêm 2
    /// loại sự kiện ngoài văn bản ("sources" — các đoạn tài liệu đã dùng, và "done" — id/thời
    /// gian của tin nhắn đã lưu), nên tự viết khung là cách gọn và rõ nhất.
    ///
    /// ⚠️ Response.Body.FlushAsync() sau MỖI mẩu là bắt buộc: không flush thì ASP.NET Core gom
    /// buffer rồi gửi một lần lúc kết thúc — người dùng sẽ thấy y hệt bản không streaming.
    ///
    /// Client (sendMessageStreaming trong zenith.js) tự lùi về /chat/send nếu endpoint này hỏng
    /// TRƯỚC khi chữ đầu tiên kịp hiện ra ⇒ streaming lỗi cũng không làm mất tính năng chat.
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

        var userId = CurrentUser.UserId;
        if (userId == null)
        {
            await WriteSseAsync(new { type = "error", message = "Phiên đăng nhập đã hết hạn" }, ct);
            return;
        }

        // 🆕 (2026-10-07, đợt 23) ĐO đường streaming — đường mà gần như mọi lượt chat thật đi qua.
        // PerfTimer "NF-P-02 AiChat" chỉ nằm trong SendMessageCommand (đường dự phòng không
        // streaming), nên bảng số đo trước đây không có lấy một dòng nào cho trải nghiệm chat thật.
        // Hai con số, vì với streaming chúng khác hẳn nhau về ý nghĩa:
        //   • "tới chữ đầu tiên" — khoảng người dùng nhìn màn hình trống (mốc 4 giây);
        //   • "trọn câu trả lời" — đúng định nghĩa NF-P-02 (mốc 8 giây).
        var dongHoChat = System.Diagnostics.Stopwatch.StartNew();
        var daGhiChuDau = false;

        // ── BƯỚC 1: chuẩn bị (lưu câu hỏi, embed, tìm chunk). Chưa gửi chữ nào nên lỗi ở đây
        //    vẫn báo lại sạch sẽ được.
        ChatStreamPreparation prep;
        try
        {
            var prepResult = await _sendStream.PrepareAsync(
                new SendMessageStreamCommand { UserId = userId.Value, Dto = dto }, ct);

            if (!prepResult.IsSuccess || prepResult.Data == null)
            {
                await WriteSseAsync(new { type = "error", message = prepResult.Message }, ct);
                return;
            }
            prep = prepResult.Data;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat stream: lỗi ở bước chuẩn bị");
            await WriteSseAsync(new { type = "error", message = "Không chuẩn bị được ngữ cảnh trả lời" }, ct);
            return;
        }

        // Gửi danh sách nguồn TRƯỚC khi đẩy chữ — client hiện chip "Đoạn #n" ngay lập tức,
        // không phải đợi hết câu trả lời.
        await WriteSseAsync(new { type = "sources", chunks = prep.SourceChunks }, ct);

        // ── BƯỚC 2: đẩy nội dung ────────────────────────────────────────────────────────
        var answer = new System.Text.StringBuilder();

        if (!prep.RequiresAi)
        {
            // Không đủ ngữ cảnh ⇒ câu dự phòng, gửi luôn 1 lần (cố tình KHÔNG gọi AI để
            // model không bịa nội dung ngoài tài liệu).
            answer.Append(prep.DirectAnswer);
            await WriteSseAsync(new { type = "delta", text = prep.DirectAnswer }, ct);
        }
        else
        {
            var streamFailed = false;
            try
            {
                await foreach (var delta in _sendStream.StreamAnswerAsync(prep, ct).WithCancellation(ct))
                {
                    if (!daGhiChuDau)
                    {
                        daGhiChuDau = true;
                        Zenith.Application.Common.PerfStats.Record(
                            "NF-P-02a ChatStream — tới chữ đầu tiên", (int)dongHoChat.ElapsedMilliseconds, 4000);
                    }
                    answer.Append(delta);
                    await WriteSseAsync(new { type = "delta", text = delta }, ct);
                }
            }
            catch (OperationCanceledException)
            {
                // Người dùng đóng tab / rời trang — không phải lỗi, và cũng không còn ai để gửi.
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Chat stream: lỗi khi đang nhận dữ liệu từ AI");
                await WriteSseAsync(new { type = "error", message = "Mất kết nối tới AI khi đang trả lời" }, ct);
                streamFailed = true;
            }

            // Hỏng mà chưa có chữ nào ⇒ không lưu gì cả, để client lùi về đường không streaming.
            if (streamFailed && answer.Length == 0) return;

            // 🔧 (2026-10-21, đợt 25) Hỏng khi ĐÃ có một phần chữ ⇒ vẫn lưu phần đó vào lịch sử,
            // nhưng đánh dấu là dở dang để FinalizeAsync không đưa nó vào bộ nhớ đệm ngữ nghĩa.
            prep.AnswerIncomplete = streamFailed;

            // Chỉ ghi lượt CÓ gọi mô hình và chạy trọn: câu lấy từ bộ nhớ đệm hay câu dự phòng xong
            // trong vài mili-giây, trộn vào sẽ kéo trung vị xuống một con số không ai trải nghiệm.
            if (!streamFailed)
                Zenith.Application.Common.PerfStats.Record(
                    "NF-P-02 ChatStream — trọn câu trả lời", (int)dongHoChat.ElapsedMilliseconds, 8000);
        }

        // ── BƯỚC 3: lưu tin nhắn AI + activity log ──────────────────────────────────────
        try
        {
            // 🔧 (2026-09-03) LƯU bằng CancellationToken.None, KHÔNG dùng ct của request.
            //
            // Tới đây mô hình đã sinh xong câu trả lời — tiền đã tiêu, việc còn lại chỉ là ghi
            // xuống cơ sở dữ liệu. Nếu người dùng đóng tab đúng lúc này thì ct đã bị huỷ, và
            // SaveChangesAsync(ct) ném ngay lập tức: cả cặp hỏi–đáp KHÔNG được lưu, lịch sử
            // chat mất một lượt, và lần sau hỏi lại đúng câu đó vẫn phải gọi mô hình lần nữa.
            //
            // Nguyên tắc: huỷ request được phép dừng việc SINH RA nội dung, nhưng không được
            // phép dừng việc GHI BỀN VỮNG thứ đã sinh ra xong. Phần stream ở trên vẫn dùng ct
            // bình thường — đó mới là chỗ việc huỷ có ý nghĩa.
            var finalResult = await _sendStream.FinalizeAsync(userId.Value, prep, answer.ToString(), CancellationToken.None);
            await WriteSseAsync(new
            {
                type = "done",
                id = finalResult.Data?.Id,
                createdAt = finalResult.Data?.CreatedAt,
                sourceChunks = prep.SourceChunks,
                saved = true,

                // 🔧 (2026-09-03) GỬI KÈM kết quả kiểm chứng bám nguồn.
                //
                // Thiếu trường này thì bước kiểm chứng hoàn toàn vô ích trong phiên đang chat:
                // người dùng chờ thêm vài giây, còn bảng kết quả CHỈ hiện sau khi tải lại
                // trang (vì nó render qua Razor từ ChatMessage.GroundednessJson). Trả tiền
                // bằng thời gian chờ mà không nhận lại gì là kiểu hỏng tệ nhất về trải nghiệm.
                groundedness = finalResult.Data?.Groundedness is { } bn
                    ? new
                    {
                        percent = bn.GroundedPercent,
                        summary = bn.Summary,
                        claims = bn.Claims.Select(c => new
                        {
                            text  = c.Text,
                            label = Zenith.Application.Features.Chat.GroundednessAnalyzer.SupportLabel(c.Support),
                            css   = Zenith.Application.Features.Chat.GroundednessAnalyzer.SupportCssClass(c.Support)
                        })
                    }
                    : null,

                // 🆕 (2026-09-15, đợt 14) BẢNG "VÌ SAO AI TRẢ LỜI VẬY".
                //
                // Các con số này vốn đã được tính trong một lượt hỏi rồi bị vứt đi ngay khi
                // RagRetrievalService trả về. Gửi kèm ở đây là chỗ RẺ NHẤT: không thêm lượt
                // gọi mạng nào, không thêm truy vấn nào, chỉ là thôi không vứt nữa.
                // Tuần tự hoá bằng chính JsonSerializer của khung SSE nên không cần ánh xạ tay.
                explain = prep.Explain
            }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat stream: lỗi khi lưu câu trả lời");
            // Chữ đã hiện đủ trên màn hình rồi — chỉ cần báo để client biết lịch sử có thể chưa lưu.
            await WriteSseAsync(new { type = "done", saved = false }, ct);
        }
    }

    /// <summary>
    /// Ghi 1 khung SSE đúng chuẩn ("data: {json}\n\n") rồi flush ngay.
    /// Serialize camelCase cho khớp quy ước đặt tên phía JavaScript.
    /// </summary>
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
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new List<object>());

        var result = await _getSessions.HandleAsync(new GetChatSessionsQuery { UserId = userId.Value });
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
    /// 🆕 (2026-10-21, đợt 26) BẰNG CHỨNG cho một trích dẫn: nội dung đoạn đã tách đoạn văn, kèm
    /// 1–3 câu trong đó mà câu trả lời dựa vào (EvidenceFinder) để trình duyệt tô sáng.
    ///
    /// POST thay vì GET vì phải gửi kèm chữ câu trả lời (có thể vài nghìn ký tự — quá dài cho chuỗi
    /// truy vấn). Chữ đó chỉ dùng để CHẤM ĐIỂM so khớp, không lưu, không đưa vào AI, nên người dùng
    /// có sửa nó cũng chỉ làm sai phần tô sáng của chính họ. Quyền đọc đoạn vẫn do
    /// GetDocumentChunkQueryHandler kiểm như endpoint <see cref="Source"/>.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Evidence([FromBody] EvidenceRequest? body, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Chưa đăng nhập" });
        if (body == null) return Json(new { success = false, message = "Thiếu dữ liệu" });

        var result = await _getChunk.HandleAsync(new GetDocumentChunkQuery
        {
            UserId     = userId.Value,
            DocumentId = body.DocumentId,
            ChunkIndex = body.ChunkIndex
        });
        if (!result.IsSuccess || result.Data == null)
            return Json(new { success = false, message = result.Message });

        // Cắt câu trả lời ở 8 000 ký tự: đủ cho mọi câu trả lời thật (mô hình bị giới hạn 2 048 token),
        // và chặn việc gửi cả megabyte chữ để bắt máy chủ tách từ.
        var traLoi = body.Answer is { Length: > 8000 } dai ? dai[..8000] : body.Answer;
        var bangChung = Zenith.Application.Features.Chat.EvidenceFinder.Find(traLoi, result.Data.Content);

        return Json(new
        {
            success     = true,
            title       = result.Data.DocumentTitle,
            chunkIndex  = result.Data.ChunkIndex,
            totalChunks = result.Data.TotalChunks,
            paragraphs  = bangChung.Paragraphs,
            evidence    = bangChung.Evidence.Select(e => new { paragraph = e.Paragraph, text = e.Sentence, score = e.Score })
        });
    }

    /// <summary>
    /// 🆕 (2026-09-01, đợt 2) Trả nguyên văn một đoạn tài liệu — phục vụ việc bấm vào chip
    /// "Đoạn #3" dưới câu trả lời của AI để tự kiểm chứng.
    ///
    /// Trước đây các chip đó chỉ là chữ, bấm không ra gì: người học không có cách nào biết
    /// câu trả lời có bám tài liệu hay không, trong khi chống bịa đặt chính là lý do tồn tại
    /// của RAG. Quyền sở hữu tài liệu được kiểm trong GetDocumentChunkQueryHandler — bắt buộc,
    /// vì tham số documentId nằm lộ thiên trong HTML nên ai cũng sửa được.
    /// </summary>
    public async Task<IActionResult> Source(Guid documentId, int chunkIndex)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Chưa đăng nhập" });

        var result = await _getChunk.HandleAsync(new GetDocumentChunkQuery
        {
            UserId     = userId.Value,
            DocumentId = documentId,
            ChunkIndex = chunkIndex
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
    /// 🆕 (2026-09-02, đợt 4) Ba câu hỏi tiếp theo cho cuộc trao đổi vừa xong.
    ///
    /// Client gọi endpoint này SAU khi câu trả lời đã hiện xong (xem loadFollowUps trong
    /// zenith.js), nên độ trễ của nó không nằm trên đường chờ của người dùng.
    ///
    /// Có [EnableRateLimiting("ai")] vì nó gọi mô hình thật. Luôn trả 200 kèm danh sách có
    /// thể rỗng — KHÔNG bao giờ trả lỗi: đây là tính năng phụ trợ, và một thông báo đỏ hiện
    /// ngay sau một câu trả lời thành công sẽ khiến người dùng tưởng câu trả lời có vấn đề.
    /// </summary>
    [HttpGet]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Suggestions(Guid sessionId)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { questions = Array.Empty<string>() });

        var result = await _followUp.HandleAsync(new GetFollowUpQuestionsQuery
        {
            UserId    = userId.Value,
            SessionId = sessionId
        });

        return Json(new { questions = result.Data ?? new List<string>() });
    }
}
