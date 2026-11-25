using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Queries;

/// <summary>
/// 🆕 (2026-08-25) Trước đây ChatController.Index tự bịa <c>SessionId = Guid.NewGuid()</c> mỗi
/// lần load trang — không khớp row nào trong DB, nên khi user gửi tin nhắn, SessionId gửi lên
/// không tồn tại. Query này gọi IChatRepository.GetOrCreateSessionAsync (đã có sẵn, chỉ chưa ai
/// gọi) rồi SaveChangesAsync để đảm bảo luôn có 1 session THẬT trước khi render trang chat.
/// </summary>
public class GetOrCreateChatSessionQuery
{
    public Guid UserId { get; set; }
    public Guid? DocumentId { get; set; }
}

public class GetOrCreateChatSessionQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetOrCreateChatSessionQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<ChatSessionDto>> HandleAsync(GetOrCreateChatSessionQuery query, CancellationToken ct = default)
    {
        // 🔧 (2026-11-23, đợt 43) Kiểm tài liệu TRƯỚC khi tạo phiên — xem ChatRules.CoTheHoiTaiLieuAsync.
        if (!await ChatRules.CoTheHoiTaiLieuAsync(_uow, query.UserId, query.DocumentId, ct))
            return Result<ChatSessionDto>.NotFound(ChatRules.TaiLieuKhongHopLe);

        var session = await _uow.Chats.GetOrCreateSessionAsync(query.UserId, query.DocumentId, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<ChatSessionDto>.Success(new ChatSessionDto
        {
            Id = session.Id,
            Title = session.Title,
            DocumentId = session.DocumentId,
            DocumentTitle = session.Document?.Title,
            TotalMessages = session.TotalMessages,
            LastActiveAt = session.LastActiveAt,
            IsSocratic = session.IsSocratic,   // 🆕 (2026-09-03, đợt 5)
            CreatedAt = session.CreatedAt
        });
    }
}
