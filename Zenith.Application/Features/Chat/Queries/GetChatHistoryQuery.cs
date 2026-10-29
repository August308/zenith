using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Queries;

public class GetChatHistoryQuery { public Guid SessionId { get; set; } public Guid UserId { get; set; } }

public class GetChatHistoryQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetChatHistoryQueryHandler(IUnitOfWork uow) { _uow = uow; }

    /// <summary>
    /// 1. Validate session belongs to user
    /// 2. GetMessagesAsync(sessionId) → List[ChatMessage]
    /// 3. Map sang List[ChatMessageDto]
    /// </summary>
    public async Task<Result<List<ChatMessageDto>>> HandleAsync(GetChatHistoryQuery query, CancellationToken ct = default)
    {
        var session = await _uow.Chats.GetByIdAsync(query.SessionId, ct);
        if (session == null || session.UserId != query.UserId)
            return Result<List<ChatMessageDto>>.NotFound("Không tìm thấy cuộc hội thoại");

        var messages = await _uow.Chats.GetMessagesAsync(query.SessionId, ct);

        var dtos = messages.Select(m => new ChatMessageDto
        {
            Id = m.Id,
            Role = m.Role,
            Content = m.Content,
            SourceChunks = string.IsNullOrWhiteSpace(m.SourceChunksJson)
                ? new List<string>()
                : (JsonSerializer.Deserialize<List<string>>(m.SourceChunksJson!) ?? new List<string>()),
            TokensUsed = m.TokensUsed,
            // 🆕 (2026-09-03, đợt 5) Parse không bao giờ ném — dữ liệu cũ có thể ở định dạng
            // khác, và phần trang trí này không được phép làm sập trang lịch sử hội thoại.
            Groundedness = GroundednessAnalyzer.Parse(m.GroundednessJson),
            CreatedAt = m.CreatedAt
        }).ToList();

        return Result<List<ChatMessageDto>>.Success(dtos);
    }
}
