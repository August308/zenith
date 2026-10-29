using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Document;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Queries;

public class GetDocumentsQuery { public Guid UserId { get; set; } }

public class GetDocumentsQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetDocumentsQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<List<DocumentDto>>> HandleAsync(GetDocumentsQuery query, CancellationToken ct = default)
    {
        var docs = await _uow.Documents.GetByUserIdAsync(query.UserId, ct);
        var dtos = docs.Select(d => new DocumentDto
        {
            Id = d.Id, Title = d.Title, FileType = d.FileType,
            FileSizeBytes = d.FileSizeBytes, Status = d.Status,
            Summary = d.Summary, TotalChunks = d.TotalChunks,
            ErrorMessage = d.ErrorMessage, CreatedAt = d.CreatedAt
        }).ToList();
        return Result<List<DocumentDto>>.Success(dtos);
    }
}
