using Zenith.Application.Features.Courses;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Document;
using Zenith.Application.Features.Documents.Commands;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Queries;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Toàn bộ ghi chú của người học trên một tài liệu.
/// </summary>
public class GetDocumentNotesQuery
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
}

public class GetDocumentNotesQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetDocumentNotesQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<List<DocumentNoteDto>>> HandleAsync(
        GetDocumentNotesQuery query, CancellationToken ct = default)
    {
        var doc = await _uow.Documents.GetByIdAsync(query.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, query.UserId, ct))
            return Result<List<DocumentNoteDto>>.NotFound("Không tìm thấy tài liệu");

        var notes = await _uow.DocumentNotes.GetByDocumentAsync(query.UserId, query.DocumentId, ct);

        // Dùng chung ToDto với lệnh lưu — hai nơi tự dựng DTO một kiểu là cách chắc chắn để
        // chúng lệch nhau, đúng lỗi đã gặp với FlashcardMapper.
        var dtos = notes.Select(n => SaveDocumentNoteCommandHandler.ToDto(n, doc.TotalChunks)).ToList();

        return Result<List<DocumentNoteDto>>.Success(dtos);
    }
}
