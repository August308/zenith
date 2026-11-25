using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Application.Common.DTOs.Document;
using Zenith.Application.Features.Chat.Queries;
using Zenith.Application.Features.Courses;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents;

/// <summary>Trang Chi tiết tài liệu.</summary>
public sealed record DocumentDetailPage(DocumentDto Doc, StudyBrief.Brief? BriefData, bool IsOwner, int NoteCount, int QuizCount, int FlashcardCount);

/// <summary>Trang Đọc + hỏi (đợt 30).</summary>
public sealed record DocumentStudyPage(Guid DocumentId, string Title, int TotalChunks, int TotalPages, int ChunksPerPage,
    int? FocusChunk, Guid SessionId, List<ReaderFormat.TocItem> Toc, List<ChatMessageDto> Messages);

public sealed record MindMapPage(Guid DocumentId, string Title, bool IsReady, bool IsOwner, MindMap.Map? Map, MindMap.Drawing Drawing);

public sealed record AudioOverviewPage(Guid DocumentId, string Title, bool IsReady, AudioOverview.Script? Script, int ChunksPerPage);

public sealed record TextFile(string FileName, string Content);

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Dữ liệu các trang con của một tài liệu (Chi tiết, Đọc + hỏi, Sơ đồ tư duy, Tổng quan âm
/// thanh, bản chép lời) — trước đây DocumentController tự đọc Uow, tự kiểm quyền và tự dựng mô hình ở năm action.
///
/// Gom về đây để luật "ai được xem tài liệu này" chỉ có MỘT chỗ gọi (<see cref="DocDuocDocAsync"/>) cho cả năm trang:
/// thêm trang mới cho tài liệu thì dùng lại đúng hàm đó, không chép lại điều kiện.
/// </summary>
public class DocumentPagesService
{
    public const string KhongThayTaiLieu = "Không tìm thấy tài liệu";

    private readonly IUnitOfWork _uow;
    private readonly GetDocumentReaderQueryHandler _reader;
    private readonly GetChatHistoryQueryHandler _chatHistory;

    public DocumentPagesService(IUnitOfWork uow, GetDocumentReaderQueryHandler reader, GetChatHistoryQueryHandler chatHistory)
    {
        _uow = uow; _reader = reader; _chatHistory = chatHistory;
    }

    /// <summary>Tài liệu nếu người dùng ĐỌC được (của mình, hoặc thuộc khoá đã ghi danh); null nếu không có / không được.</summary>
    private async Task<Document?> DocDuocDocAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var doc = await _uow.Documents.GetByIdAsync(id, ct);
        return doc != null && await CourseRules.CanReadDocumentAsync(_uow, doc, userId, ct) ? doc : null;
    }

    public async Task<Result<DocumentDetailPage>> GetDetailAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        var doc = await DocDuocDocAsync(userId, id, ct);
        if (doc == null) return Result<DocumentDetailPage>.NotFound(KhongThayTaiLieu);

        var dto = new DocumentDto
        {
            Id = doc.Id, Title = doc.Title, FileType = doc.FileType, FileSizeBytes = doc.FileSizeBytes, Status = doc.Status,
            Summary = doc.Summary, TotalChunks = doc.TotalChunks, ErrorMessage = doc.ErrorMessage, CreatedAt = doc.CreatedAt
        };
        // Ba con số "bạn đã làm gì với tài liệu này" là của NGƯỜI ĐANG XEM (tài liệu khoá học dùng chung nhiều người).
        // 🔧 (đợt 43) Đếm bằng COUNT trên SQL thay vì tải hết ghi chú về rồi .Count.
        return Result<DocumentDetailPage>.Success(new DocumentDetailPage(
            dto,
            StudyBrief.Deserialize(doc.StudyBriefJson),
            doc.UserId == userId,
            await _uow.DocumentNotes.CountAsync(n => n.UserId == userId && n.DocumentId == id, ct),
            await _uow.Quizzes.CountAsync(q => q.DocumentId == id && q.UserId == userId && q.IsActive, ct),
            await _uow.Flashcards.CountAsync(f => f.DocumentId == id && f.UserId == userId, ct)));
    }

    /// <summary>
    /// Trang Đọc + hỏi: tài liệu bên trái, khung chat bên phải dùng CHUNG một phiên với /chat?documentId=… để lịch sử
    /// hỏi đáp đi theo tài liệu dù người học vào từ đâu. Quyền đọc do GetDocumentReaderQuery kiểm trước khi tạo phiên.
    /// </summary>
    public async Task<Result<DocumentStudyPage>> GetStudyAsync(Guid userId, Guid id, int? chunk, CancellationToken ct = default)
    {
        var doc = await _reader.HandleAsync(new GetDocumentReaderQuery { UserId = userId, DocumentId = id, Page = 0 }, ct);
        if (!doc.IsSuccess || doc.Data == null) return Result<DocumentStudyPage>.Failure(doc.Message, doc.StatusCode);

        var phien = await _uow.Chats.GetOrCreateSessionAsync(userId, id, ct);
        await _uow.SaveChangesAsync(ct);
        var lichSu = await _chatHistory.HandleAsync(new GetChatHistoryQuery { SessionId = phien.Id, UserId = userId }, ct);
        var tong = doc.Data.TotalChunks;
        return Result<DocumentStudyPage>.Success(new DocumentStudyPage(
            id, doc.Data.Title, tong, doc.Data.TotalPages, GetDocumentReaderQueryHandler.ChunksPerPage,
            // ?chunk= ngoài khoảng (URL sửa tay, tài liệu vừa xử lý lại ít đoạn hơn) thì bỏ qua, không cuộn tới đâu.
            chunk is int c && c >= 0 && c < tong ? c : null,
            phien.Id, doc.Data.Toc, lichSu.Data ?? new List<ChatMessageDto>()));
    }

    public async Task<Result<MindMapPage>> GetMindMapAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        var doc = await DocDuocDocAsync(userId, id, ct);
        if (doc == null) return Result<MindMapPage>.NotFound(KhongThayTaiLieu);
        var soDo = MindMap.Deserialize(doc.MindMapJson);
        return Result<MindMapPage>.Success(new MindMapPage(doc.Id, doc.Title, doc.Status == DocumentStatus.Ready, doc.UserId == userId,
            soDo, soDo == null ? MindMap.Drawing.Empty : MindMap.Layout(soDo)));
    }

    public async Task<Result<AudioOverviewPage>> GetAudioAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        var doc = await DocDuocDocAsync(userId, id, ct);
        if (doc == null) return Result<AudioOverviewPage>.NotFound(KhongThayTaiLieu);
        return Result<AudioOverviewPage>.Success(new AudioOverviewPage(doc.Id, doc.Title, doc.Status == DocumentStatus.Ready,
            AudioOverview.Deserialize(doc.AudioOverviewJson), GetDocumentReaderQueryHandler.ChunksPerPage));
    }

    /// <summary>Bản chép lời của tổng quan âm thanh dạng tệp chữ — để học sinh in hoặc đọc khi không tiện nghe.</summary>
    public async Task<Result<TextFile>> GetAudioTranscriptAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        var doc = await DocDuocDocAsync(userId, id, ct);
        if (doc == null) return Result<TextFile>.NotFound(KhongThayTaiLieu);
        var kichBan = AudioOverview.Deserialize(doc.AudioOverviewJson);
        if (kichBan == null) return Result<TextFile>.NotFound("Tài liệu này chưa có tổng quan âm thanh");
        return Result<TextFile>.Success(new TextFile("tong-quan-am-thanh.txt", AudioOverview.ToTranscript(kichBan, doc.Title)));
    }
}
