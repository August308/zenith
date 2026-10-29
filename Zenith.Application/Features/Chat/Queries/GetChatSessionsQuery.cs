using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Queries;

public class GetChatSessionsQuery { public Guid UserId { get; set; } }

public class GetChatSessionsQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetChatSessionsQueryHandler(IUnitOfWork uow) { _uow = uow; }

    /// <summary>
    /// GetSessionsByUserAsync(userId) → sort LastActiveAt desc (repo đã sort) → map List[ChatSessionDto]
    /// </summary>
    public async Task<Result<List<ChatSessionDto>>> HandleAsync(GetChatSessionsQuery query, CancellationToken ct = default)
    {
        var sessions = await _uow.Chats.GetSessionsByUserAsync(query.UserId, ct);

        // 🆕 (2026-10-07, đợt 23) Tên khoá học cho các phiên hỏi-cả-khoá. ChatSession không có
        // thuộc tính điều hướng tới Course (xem entity), nên tra một lượt theo danh sách mã.
        var maKhoa = sessions.Where(s => s.CourseId.HasValue).Select(s => s.CourseId!.Value).Distinct().ToList();
        var tenKhoa = maKhoa.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _uow.Courses.FindAsync(c => maKhoa.Contains(c.Id), ct)).ToDictionary(c => c.Id, c => c.Title);

        var dtos = sessions.Select(s => new ChatSessionDto
        {
            Id = s.Id,
            Title = s.Title,
            DocumentId = s.DocumentId,
            DocumentTitle = s.Document?.Title,
            TotalMessages = s.TotalMessages,
            LastActiveAt = s.LastActiveAt,
            IsSocratic = s.IsSocratic,
            CourseId = s.CourseId,
            CourseTitle = s.CourseId is Guid mk ? tenKhoa.GetValueOrDefault(mk, "(khoá đã xoá)") : null,
            CreatedAt = s.CreatedAt
        }).ToList();

        return Result<List<ChatSessionDto>>.Success(dtos);
    }
}
