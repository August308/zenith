using Zenith.Application.Features.Courses;
using Zenith.Application.Common;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Queries;

public class GetDocumentChunkQuery
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
    public int ChunkIndex { get; set; }
}

/// <summary>Nội dung một đoạn tài liệu, để hiện ra khi người học bấm vào chip nguồn.</summary>
public class DocumentChunkDto
{
    public Guid DocumentId { get; set; }
    public int ChunkIndex { get; set; }
    public string Content { get; set; } = string.Empty;
    public string DocumentTitle { get; set; } = string.Empty;
    public int TotalChunks { get; set; }
}

/// <summary>
/// 🆕 (2026-09-01, đợt 2) Trả nguyên văn đoạn tài liệu mà AI đã dùng để trả lời.
///
/// Đây là mắt xích còn thiếu để chip "Đoạn #3" dưới bong bóng chat bấm được — xem
/// <see cref="ChatSourceRef"/> để biết vì sao trước đây không làm được.
///
/// ⚠️ KIỂM QUYỀN SỞ HỮU LÀ BẮT BUỘC, không phải tuỳ chọn: chỉ số đoạn nằm lộ thiên trong
/// HTML, nên bất kỳ ai cũng có thể sửa tham số documentId trong lời gọi để thử đọc tài liệu
/// của người khác. Không kiểm ở đây thì endpoint này trở thành một cửa đọc trộm toàn bộ nội
/// dung tài liệu của mọi người dùng, từng đoạn một.
/// </summary>
public class GetDocumentChunkQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetDocumentChunkQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<DocumentChunkDto>> HandleAsync(GetDocumentChunkQuery query, CancellationToken ct = default)
    {
        var document = await _uow.Documents.GetByIdAsync(query.DocumentId, ct);

        // Trả CÙNG một thông báo cho "không tồn tại" và "không phải của bạn" — nếu phân biệt,
        // kẻ dò có thể lần ra tài liệu nào tồn tại trên hệ thống chỉ bằng cách đọc thông báo lỗi.
        if (document == null || !await CourseRules.CanReadDocumentAsync(_uow, document, query.UserId, ct))
            return Result<DocumentChunkDto>.NotFound("Không tìm thấy đoạn tài liệu này");

        var chunk = await _uow.Documents.GetChunkAsync(query.DocumentId, query.ChunkIndex, ct);
        if (chunk == null)
            return Result<DocumentChunkDto>.NotFound("Đoạn này không còn trong tài liệu (tài liệu có thể đã được xử lý lại)");

        return Result<DocumentChunkDto>.Success(new DocumentChunkDto
        {
            DocumentId    = document.Id,
            ChunkIndex    = chunk.ChunkIndex,
            Content       = chunk.Content,
            DocumentTitle = document.Title,
            TotalChunks   = document.TotalChunks
        });
    }
}
