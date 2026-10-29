using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Flashcards.Commands;
using Zenith.Application.Features.Documents.Commands;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🔧 (2026-08-25) Kế thừa ZenithControllerBase thay vì Controller trần — bỏ 2 dòng hardcode
/// ViewBag.UserLevel=1;ViewBag.UserXp=0; (sidebar sai Level/XP). Delete() giờ gọi
/// DeleteDocumentCommandHandler thật thay vì luôn báo "Sẽ implement sau".
/// </summary>
public class DocumentController : ZenithControllerBase
{
    private readonly UploadDocumentCommandHandler _upload;
    private readonly GetDocumentsQueryHandler     _getAll;
    private readonly DeleteDocumentCommandHandler _delete;
    // 🆕 (2026-09-02, đợt 4) Trình đọc tài liệu + tạo thẻ từ đoạn bôi đen.
    private readonly GetDocumentReaderQueryHandler _reader;
    private readonly CreateFlashcardsFromSelectionCommandHandler _selectionCards;
    // 🆕 (2026-09-03, đợt 5) Ghi chú và tô sáng trong trình đọc.
    private readonly SaveDocumentNoteCommandHandler _saveNote;
    private readonly DeleteDocumentNoteCommandHandler _deleteNote;
    // 🆕 (2026-09-04, đợt 6) Lộ trình học dựng từ mục lục tài liệu.
    private readonly GetDocumentOutlineQueryHandler _outline;
    // 🆕 (2026-09-07, đợt 7) Xuất đề cương ôn tập từ ghi chú + mục lục.
    private readonly Zenith.Application.Features.Export.Queries.ExportStudyGuideQueryHandler _studyGuide;
    // 🆕 (2026-10-07, đợt 23) Bản tóm lược để học + lịch sử hội thoại cho màn chia đôi "đọc + hỏi".
    private readonly GenerateStudyBriefCommandHandler _brief;
    private readonly Zenith.Application.Features.Chat.Queries.GetChatHistoryQueryHandler _chatHistory;
    private readonly ReprocessDocumentCommandHandler _reprocess;   // 🆕 (2026-10-21, đợt 25) xử lý lại tài liệu
    private readonly GenerateMindMapCommandHandler _mindMap;        // 🆕 (2026-10-21, đợt 26) sơ đồ tư duy
    private readonly GenerateAudioOverviewCommandHandler _audio;    // 🆕 (2026-10-22, đợt 27) tổng quan âm thanh

    public DocumentController(
        UploadDocumentCommandHandler upload,
        GetDocumentsQueryHandler getAll,
        DeleteDocumentCommandHandler delete,
        GetDocumentReaderQueryHandler reader,
        CreateFlashcardsFromSelectionCommandHandler selectionCards,
        SaveDocumentNoteCommandHandler saveNote,
        DeleteDocumentNoteCommandHandler deleteNote,
        GetDocumentOutlineQueryHandler outline,
        Zenith.Application.Features.Export.Queries.ExportStudyGuideQueryHandler studyGuide,
        GenerateStudyBriefCommandHandler brief,
        Zenith.Application.Features.Chat.Queries.GetChatHistoryQueryHandler chatHistory,
        ReprocessDocumentCommandHandler reprocess,
        GenerateMindMapCommandHandler mindMap,
        GenerateAudioOverviewCommandHandler audio,
        ICurrentUserService currentUser,
        IUnitOfWork uow) : base(currentUser, uow)
    {
        _upload = upload; _getAll = getAll; _delete = delete;
        _reader = reader; _selectionCards = selectionCards;
        _saveNote = saveNote; _deleteNote = deleteNote;
        _outline = outline; _studyGuide = studyGuide;
        _brief = brief; _chatHistory = chatHistory;
        _reprocess = reprocess;
        _mindMap = mindMap;
        _audio = audio;
    }

    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) Tải ĐỀ CƯƠNG ÔN TẬP: ghi chú của người học xếp theo mục lục
    /// tài liệu, kèm mức thành thạo và danh sách "đang yếu mà chưa ghi chú gì".
    ///
    /// GET chứ không POST: thao tác CHỈ ĐỌC, không ghi gì và không tốn hạn mức API — đúng
    /// ngữ nghĩa của GET, và nhờ vậy người dùng lưu được liên kết. Cùng khuôn với Quiz.Export.
    /// Kiểm quyền sở hữu nằm trong handler.
    /// </summary>
    public async Task<IActionResult> StudyGuide(Guid id)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _studyGuide.HandleAsync(
            new Zenith.Application.Features.Export.Queries.ExportStudyGuideQuery
            {
                UserId     = userId.Value,
                DocumentId = id
            });

        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Outline", new { id });
        }

        // BOM UTF-8 tường minh, cùng lý do với Quiz.Export: File(string, ...) mặc định ghi
        // UTF-8 KHÔNG BOM, và khi đó Word trên Windows mở bằng bảng mã hệ thống ⇒ toàn bộ
        // tiếng Việt có dấu thành ký tự rác.
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(System.Text.Encoding.UTF8.GetBytes(result.Data.Content))
            .ToArray();

        return File(bytes, result.Data.ContentType, result.Data.FileName);
    }

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) LỘ TRÌNH HỌC của một tài liệu: cây mục lục kèm mức thành thạo.
    ///
    /// GET và không ghi gì, nên không cần antiforgery. Quyền sở hữu do handler kiểm — bộ điều
    /// khiển KHÔNG tự kiểm lại, để chỉ có đúng một nơi định nghĩa luật đó (nếu hai nơi cùng
    /// kiểm thì sớm muộn một nơi bị sửa còn nơi kia thì không).
    /// </summary>
    public async Task<IActionResult> Outline(Guid id)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _outline.HandleAsync(new GetDocumentOutlineQuery
        {
            UserId     = userId.Value,
            DocumentId = id
        });

        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Index");
        }

        return View(result.Data);
    }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Lưu một ghi chú / vùng tô sáng.
    ///
    /// POST + antiforgery vì nó ghi cơ sở dữ liệu. KHÔNG gắn rate limit "ai": thao tác này
    /// hoàn toàn cục bộ, không gọi mô hình nào — chặn nó chỉ làm phiền người đang ghi chép
    /// nhanh, mà ghi chép nhanh chính là hành vi ta muốn khuyến khích.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveNote(
        Guid id, int chunkIndex, string selectedText, string? content, string? colorTag, int page = 0)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _saveNote.HandleAsync(new SaveDocumentNoteCommand
        {
            UserId       = userId.Value,
            DocumentId   = id,
            ChunkIndex   = chunkIndex,
            SelectedText = selectedText,
            Content      = content,
            ColorTag     = colorTag
        });

        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;

        // Ở lại đúng trang đang đọc — cùng lập luận với SelectionCards ở trên: không cắt ngang
        // mạch đọc của người học.
        return RedirectToAction("Read", new { id, page });
    }

    /// <summary>🆕 (2026-09-03, đợt 5) Xoá một ghi chú.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteNote(Guid id, Guid noteId, int page = 0)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _deleteNote.HandleAsync(new DeleteDocumentNoteCommand
        {
            UserId = userId.Value,
            NoteId = noteId
        });

        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;
        return RedirectToAction("Read", new { id, page });
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Đọc tài liệu ngay trong app.
    ///
    /// Xem GetDocumentReaderQueryHandler để biết vì sao đọc theo DocumentChunk chứ không nhúng
    /// file PDF gốc. Tóm tắt: đoạn trên màn hình phải TRÙNG với đơn vị mà RAG đánh chỉ mục,
    /// nếu không thì bôi đen xong hỏi AI sẽ không hỏi đúng vào đoạn đó.
    /// </summary>
    public async Task<IActionResult> Read(Guid id, int page = 0)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _reader.HandleAsync(new GetDocumentReaderQuery
        {
            UserId     = userId.Value,
            DocumentId = id,
            Page       = page
        });

        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Detail", new { id });
        }

        return View(result.Data);
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Tạo flashcard từ đoạn văn người học vừa bôi đen.
    ///
    /// POST + antiforgery vì nó ghi DB và gọi mô hình; [EnableRateLimiting("ai")] cùng nhóm
    /// với các đường sinh nội dung khác để bôi đen liên tục không đốt hết hạn mức.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> SelectionCards(Guid id, string selectedText, int page = 0)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _selectionCards.HandleAsync(new CreateFlashcardsFromSelectionCommand
        {
            UserId       = userId.Value,
            DocumentId   = id,
            SelectedText = selectedText
        });

        TempData[result.IsSuccess && result.Data > 0 ? "Success" : "Error"] = result.Message;

        // Ở LẠI đúng trang đang đọc. Nhảy sang màn ôn tập ngay sẽ cắt ngang mạch đọc — khác
        // hẳn trường hợp tạo thẻ từ câu sai, nơi người học vừa kết thúc một bài và đang rảnh.
        return RedirectToAction("Read", new { id, page });
    }

    public async Task<IActionResult> Index()
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        var result = await _getAll.HandleAsync(new GetDocumentsQuery { UserId = userId.Value });
        return View(result.Data ?? new List<Zenith.Application.Common.DTOs.Document.DocumentDto>());
    }

    /// <summary>
    /// 🔧 (2026-09-13, đợt 10) Trang Chi tiết nay MỞ CHO CẢ TÀI LIỆU KHOÁ HỌC.
    ///
    /// Bản cũ tìm tài liệu trong danh sách CỦA CHÍNH NGƯỜI DÙNG, nên sinh viên đang đọc tài liệu
    /// của khoá mà bấm nút "Chi tiết" ngay trên trang đọc thì nhận 404 — đúng lỗi thấy trong lần
    /// chạy thử: /document/read/... trả 200 còn /document/detail/... trả 404 liền sau đó.
    /// Quyền đọc hỏi CourseRules như mọi đường khác, nên chủ sở hữu, Admin và sinh viên đã ghi
    /// danh đều vào được, người ngoài vẫn nhận 404.
    /// </summary>
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var doc = await Uow.Documents.GetByIdAsync(id, ct);
        if (doc == null || !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(Uow, doc, userId.Value, ct))
            return NotFound();

        var dto = new Zenith.Application.Common.DTOs.Document.DocumentDto
        {
            Id = doc.Id,
            Title = doc.Title,
            FileType = doc.FileType,
            FileSizeBytes = doc.FileSizeBytes,
            Status = doc.Status,
            Summary = doc.Summary,
            TotalChunks = doc.TotalChunks,
            ErrorMessage = doc.ErrorMessage,
            CreatedAt = doc.CreatedAt
        };

        // 🔧 (2026-10-07, đợt 23) Trang chi tiết nay là "trang chủ" của tài liệu: kèm bản tóm lược
        // để học (nếu đã soạn) và ba con số cho biết người học đã làm gì với tài liệu này.
        var maNguoi = userId.Value;
        return View(new Zenith.Web.Models.DocumentDetailViewModel
        {
            Doc = dto,
            BriefData = Zenith.Application.Features.Documents.StudyBrief.Deserialize(doc.StudyBriefJson),
            IsOwner = doc.UserId == maNguoi,
            NoteCount = (await Uow.DocumentNotes.GetByDocumentAsync(maNguoi, id, ct)).Count,
            QuizCount = await Uow.Quizzes.CountAsync(q => q.DocumentId == id && q.UserId == maNguoi && q.IsActive, ct),
            FlashcardCount = await Uow.Flashcards.CountAsync(f => f.DocumentId == id && f.UserId == maNguoi, ct)
        });
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Soạn (hoặc soạn lại) BẢN TÓM LƯỢC ĐỂ HỌC của tài liệu — xem StudyBrief.
    /// POST + antiforgery vì ghi cơ sở dữ liệu; [EnableRateLimiting("ai")] vì gọi mô hình — nhờ dấu
    /// đó nó cũng tự được tính vào hạn mức AI theo ngày (ZenithControllerBase).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> GenerateBrief(Guid id, bool force = false, CancellationToken ct = default)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _brief.HandleAsync(new GenerateStudyBriefCommand
        {
            UserId = userId.Value,
            DocumentId = id,
            Force = force
        }, ct);

        if (!result.IsSuccess) TempData["Error"] = result.Message;
        else TempData["Success"] = "Đã soạn xong bản tóm lược.";
        return RedirectToAction("Detail", new { id });
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) MÀN CHIA ĐÔI "đọc + hỏi": tài liệu bên trái, khung hỏi đáp bên phải.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Trình đọc và khung chat là hai trang riêng. Câu trả lời của AI có chip "Đoạn #12", nhưng
    /// muốn xem đoạn 12 nằm ở đâu trong tài liệu thì phải rời trang chat; còn đang đọc mà muốn hỏi
    /// thì phải rời trang đọc và mất chỗ đang đọc. Hai nửa của cùng một việc — đọc tài liệu và hỏi
    /// về nó — không bao giờ nằm trên cùng một màn hình.
    ///
    /// Ở đây bấm vào nguồn là cuộn tới đúng đoạn đó ngay bên cạnh và tô sáng nó: lời hứa "kiểm
    /// chứng được" của RAG thành một cú bấm.
    ///
    /// Nội dung tài liệu KHÔNG dựng sẵn ở máy chủ: trang nạp từng trang đoạn qua /document/chunks
    /// (xem action Chunks) để nhảy tới một đoạn bất kỳ mà không tải lại trang — tải lại sẽ làm mất
    /// câu trả lời đang hiện dần.
    /// </summary>
    public async Task<IActionResult> Study(Guid id, int? chunk = null, CancellationToken ct = default)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        // Dùng lại truy vấn của trình đọc cho trang 0: nó kiểm quyền đọc và báo lỗi "chưa xử lý
        // xong" bằng đúng lời đã có, khỏi viết lại hai phép kiểm đó ở đây.
        var result = await _reader.HandleAsync(new GetDocumentReaderQuery { UserId = userId.Value, DocumentId = id, Page = 0 }, ct);
        if (!result.IsSuccess || result.Data == null)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Detail", new { id });
        }

        // Phiên hỏi đáp của (người này, tài liệu này) — cùng phiên với trang Hỏi tài liệu, nên
        // hỏi ở đâu thì lịch sử cũng hiện ở cả hai nơi.
        var phien = await Uow.Chats.GetOrCreateSessionAsync(userId.Value, id, ct);
        await Uow.SaveChangesAsync(ct);
        var lichSu = await _chatHistory.HandleAsync(
            new Zenith.Application.Features.Chat.Queries.GetChatHistoryQuery { SessionId = phien.Id, UserId = userId.Value }, ct);

        var tong = result.Data.TotalChunks;
        return View(new Zenith.Web.Models.DocumentStudyViewModel
        {
            DocumentId = id,
            Title = result.Data.Title,
            TotalChunks = tong,
            TotalPages = result.Data.TotalPages,
            ChunksPerPage = GetDocumentReaderQueryHandler.ChunksPerPage,
            FocusChunk = chunk is int c && c >= 0 && c < tong ? c : null,
            SessionId = phien.Id,
            Toc = result.Data.Toc,   // 🆕 (đợt 30) cột mục lục bên trái
            Panel = new Zenith.Web.Models.ChatPanelViewModel
            {
                Messages = lichSu.Data ?? new List<Zenith.Application.Common.DTOs.Chat.ChatMessageDto>(),
                ShowDocumentNames = false,
                Greeting = "👋 Đọc tới đâu thắc mắc tới đó cứ hỏi. Mỗi câu trả lời kèm số đoạn nguồn — bấm vào là tài liệu bên trái cuộn tới đúng đoạn đó.",
                InputPlaceholder = "Hỏi về tài liệu đang đọc..."
            }
        });
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Một TRANG đoạn của tài liệu dạng JSON, cho màn chia đôi nạp dần.
    /// Cùng truy vấn (và cùng phép kiểm quyền) với trình đọc; đoạn được tách sẵn thành các đoạn
    /// văn bằng TextCleanup.SplitParagraphs để trình duyệt chỉ việc đặt chữ vào thẻ p.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Chunks(Guid id, int page = 0, CancellationToken ct = default)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return Json(new { success = false, message = "Chưa đăng nhập" });

        var result = await _reader.HandleAsync(new GetDocumentReaderQuery { UserId = userId.Value, DocumentId = id, Page = page }, ct);
        if (!result.IsSuccess || result.Data == null)
            return Json(new { success = false, message = result.Message });

        return Json(new
        {
            success = true,
            page = result.Data.Page,
            totalPages = result.Data.TotalPages,
            chunks = result.Data.Chunks.Select(c => new
            {
                index = c.ChunkIndex,
                paragraphs = Zenith.Application.Features.Documents.TextCleanup.SplitParagraphs(c.Content)
            })
        });
    }

    [HttpPost]
    // 🔧 (2026-09-03) [ValidateAntiForgeryToken] — chống CSRF.
    // View đã phát token (tag helper form tự chèn) nhưng máy chủ KHÔNG kiểm thì token đó vô
    // nghĩa: một trang bất kỳ có thể dựng form POST tới đây và trình duyệt vẫn gửi kèm
    // cookie đăng nhập. Các action ghi khác (Next, Retry, MistakeCards, Profile.Update,
    // Document.Read/SelectionCards) đều đã kiểm — đây là những chỗ còn sót.
    [ValidateAntiForgeryToken]
    // 🆕 (2026-09-18) Hạn mức "ai": mỗi lần tải lên kéo theo một loạt lời gọi embedding Cohere
    // CÓ TÍNH TIỀN trong việc nền. Endpoint này trước đây không có hạn mức nào, tức là một vòng
    // lặp tải lên đơn giản là đốt sạch hạn mức của chủ dự án.
    [EnableRateLimiting("ai")]
    [RequestSizeLimit(21_000_000)]
    public async Task<IActionResult> Upload(IFormFile file, string title, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");
        if (file == null || file.Length == 0) { TempData["Error"] = "Bạn chưa chọn tệp nào"; return RedirectToAction("Index"); }

        using var stream = file.OpenReadStream();
        var result = await _upload.HandleAsync(new UploadDocumentCommand
        {
            UserId = userId.Value,
            Title  = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(file.FileName) : title,
            FileStream = stream, FileName = file.FileName,
            ContentType = file.ContentType, FileSize = file.Length
        }, ct);
        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;
        return RedirectToAction("Index");
    }

    [HttpPost]
    // 🔧 (2026-09-03) [ValidateAntiForgeryToken] — chống CSRF.
    // View đã phát token (tag helper form tự chèn) nhưng máy chủ KHÔNG kiểm thì token đó vô
    // nghĩa: một trang bất kỳ có thể dựng form POST tới đây và trình duyệt vẫn gửi kèm
    // cookie đăng nhập. Các action ghi khác (Next, Retry, MistakeCards, Profile.Update,
    // Document.Read/SelectionCards) đều đã kiểm — đây là những chỗ còn sót.
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _delete.HandleAsync(new DeleteDocumentCommand { DocumentId = id, UserId = userId.Value });
        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;
        return RedirectToAction("Index");
    }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 25) XỬ LÝ LẠI. Không có <paramref name="id"/> ⇒ xử lý lại MỌI tài liệu của
    /// người dùng được phép (dùng khi chuyển sang Qdrant mới). Xem ReprocessDocumentCommand vì sao cần.
    /// Gắn hạn mức "ai" vì mỗi lượt xử lý lại gọi API nhúng vector và tóm tắt — bấm liên tục là đốt hạn mức.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Reprocess(Guid? id, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _reprocess.HandleAsync(new ReprocessDocumentCommand { UserId = userId.Value, DocumentId = id }, ct);
        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;
        return RedirectToAction("Index");
    }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 26) Trang SƠ ĐỒ TƯ DUY của tài liệu. Chỉ ĐỌC bản đã lưu — không gọi AI ở
    /// GET, để mở trang không bao giờ tốn lượt AI ngoài ý muốn (kể cả khi trình duyệt tải trước trang).
    /// Chưa có sơ đồ thì trang hiện nút "Dựng sơ đồ" (POST <see cref="GenerateMindMap"/>).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> MindMap(Guid id, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var doc = await Uow.Documents.GetByIdAsync(id, ct);
        if (doc == null || !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(Uow, doc, userId.Value, ct))
            return NotFound();

        var soDo = Zenith.Application.Features.Documents.MindMap.Deserialize(doc.MindMapJson);
        return View(new Zenith.Web.Models.MindMapViewModel
        {
            DocumentId = doc.Id,
            Title = doc.Title,
            IsReady = doc.Status == Zenith.Domain.Enums.DocumentStatus.Ready,
            Map = soDo,
            // Bố cục tính ở máy chủ (MindMap.Layout, thuần, có test) — view chỉ việc in toạ độ ra SVG.
            Drawing = soDo == null ? Zenith.Application.Features.Documents.MindMap.Drawing.Empty : Zenith.Application.Features.Documents.MindMap.Layout(soDo),
            // Nút "Ôn nhánh này" tạo quiz/thẻ nhắm chủ đề từ TÀI LIỆU CỦA CHÍNH NGƯỜI DÙNG
            // (GenerateTargetedPracticeCommand chỉ tìm trong tài liệu họ sở hữu) — với tài liệu khoá học
            // của người khác thì nút đó không có nội dung để bám, nên chỉ hiện cho chủ tài liệu.
            IsOwner = doc.UserId == userId.Value
        });
    }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 26) Dựng (force = true: dựng lại) sơ đồ tư duy. POST + antiforgery vì ghi
    /// cơ sở dữ liệu; hạn mức "ai" vì gọi mô hình.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> GenerateMindMap(Guid id, bool force = false, CancellationToken ct = default)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _mindMap.HandleAsync(new GenerateMindMapCommand { UserId = userId.Value, DocumentId = id, Force = force }, ct);
        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;
        return RedirectToAction("MindMap", new { id });
    }

    // ── 🆕 (2026-10-22, đợt 27) TỔNG QUAN ÂM THANH ─────────────────────────────────────────────────

    /// <summary>
    /// Trang nghe "Tổng quan âm thanh". Như trang sơ đồ tư duy: GET chỉ ĐỌC bản đã lưu, không bao giờ gọi AI
    /// (trình duyệt tải trước trang cũng không tốn lượt). Chưa có kịch bản thì trang hiện biểu mẫu tạo.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Audio(Guid id, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var doc = await Uow.Documents.GetByIdAsync(id, ct);
        if (doc == null || !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(Uow, doc, userId.Value, ct))
            return NotFound();

        return View("AudioOverview", new Zenith.Web.Models.AudioOverviewViewModel
        {
            DocumentId = doc.Id,
            Title = doc.Title,
            IsReady = doc.Status == Zenith.Domain.Enums.DocumentStatus.Ready,
            Script = Zenith.Application.Features.Documents.AudioOverview.Deserialize(doc.AudioOverviewJson),
            ChunksPerPage = GetDocumentReaderQueryHandler.ChunksPerPage
        });
    }

    /// <summary>Tạo (force = true: tạo lại) kịch bản. POST + antiforgery vì ghi CSDL; hạn mức "ai" vì gọi mô hình.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> GenerateAudio(Guid id, string? format, string? focus, bool force = false, CancellationToken ct = default)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var result = await _audio.HandleAsync(new GenerateAudioOverviewCommand
        {
            UserId = userId.Value, DocumentId = id, Format = format, Focus = focus, Force = force
        }, ct);
        TempData[result.IsSuccess ? "Success" : "Error"] = result.Message;
        return RedirectToAction("Audio", new { id });
    }

    /// <summary>
    /// Tải kịch bản dạng chữ (.txt, UTF-8 có BOM để Notepad cũ trên Windows hiện đúng dấu tiếng Việt). GET vì
    /// chỉ đọc — lưu được liên kết, cùng khuôn với StudyGuide.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> AudioTranscript(Guid id, CancellationToken ct)
    {
        var userId = CurrentUser.UserId;
        if (userId == null) return RedirectToAction("Login", "Auth");

        var doc = await Uow.Documents.GetByIdAsync(id, ct);
        if (doc == null || !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(Uow, doc, userId.Value, ct))
            return NotFound();
        var kichBan = Zenith.Application.Features.Documents.AudioOverview.Deserialize(doc.AudioOverviewJson);
        if (kichBan == null) return NotFound();

        var chu = Zenith.Application.Features.Documents.AudioOverview.ToTranscript(kichBan, doc.Title);
        var bytes = System.Text.Encoding.UTF8.GetPreamble()
            .Concat(System.Text.Encoding.UTF8.GetBytes(chu)).ToArray();
        return File(bytes, "text/plain; charset=utf-8", "tong-quan-am-thanh.txt");
    }
}
