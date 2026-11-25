using Zenith.Application.Common;

namespace Zenith.Application.Features.Chat.Queries;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) BẰNG CHỨNG cho một trích dẫn (tính năng đợt 26) — trước đây ghép thẳng trong
/// ChatController.Evidence. Nội dung đoạn đã tách đoạn văn, kèm 1–3 câu trong đó mà câu trả lời dựa vào
/// (EvidenceFinder) để trình duyệt tô sáng. Quyền đọc đoạn do GetDocumentChunkQueryHandler kiểm.
/// </summary>
public class GetChunkEvidenceQuery
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
    public int ChunkIndex { get; set; }
    /// <summary>Chữ của câu trả lời đang hiện trong bong bóng chat — chỉ dùng để so khớp, không lưu, không gửi AI.</summary>
    public string? Answer { get; set; }
}

public sealed record ChunkEvidenceDto(string Title, int ChunkIndex, int TotalChunks,
    IReadOnlyList<string> Paragraphs, IReadOnlyList<EvidenceFinder.Evidence> Evidence);

public class GetChunkEvidenceQueryHandler
{
    /// <summary>
    /// Cắt câu trả lời ở 8 000 ký tự: đủ cho mọi câu trả lời thật (mô hình bị giới hạn 2 048 token), và chặn việc
    /// gửi cả megabyte chữ để bắt máy chủ tách từ.
    /// </summary>
    public const int MaxAnswerLength = 8000;

    private readonly GetDocumentChunkQueryHandler _chunk;
    public GetChunkEvidenceQueryHandler(GetDocumentChunkQueryHandler chunk) { _chunk = chunk; }

    public async Task<Result<ChunkEvidenceDto>> HandleAsync(GetChunkEvidenceQuery query, CancellationToken ct = default)
    {
        var doan = await _chunk.HandleAsync(new GetDocumentChunkQuery
        {
            UserId = query.UserId,
            DocumentId = query.DocumentId,
            ChunkIndex = query.ChunkIndex
        }, ct);
        if (!doan.IsSuccess || doan.Data == null) return Result<ChunkEvidenceDto>.Failure(doan.Message, doan.StatusCode);

        var traLoi = query.Answer is { Length: > MaxAnswerLength } dai ? dai[..MaxAnswerLength] : query.Answer;
        var bangChung = EvidenceFinder.Find(traLoi, doan.Data.Content);
        return Result<ChunkEvidenceDto>.Success(new ChunkEvidenceDto(doan.Data.DocumentTitle, doan.Data.ChunkIndex,
            doan.Data.TotalChunks, bangChung.Paragraphs, bangChung.Evidence));
    }
}
