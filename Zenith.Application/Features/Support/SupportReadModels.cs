using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Support;

// 🆕 (2026-11-23, đợt 43) Bản ĐỌC của thư hỗ trợ cho các trang /support và /admin/support (view trước đây nhận entity).

public sealed record SupportThreadInfo(Guid Id, Guid UserId, int Kind, int Status, string Subject, DateTime LastMessageAtUtc,
    bool UserUnread, bool AdminUnread)
{
    public static SupportThreadInfo From(SupportThread t) => new(t.Id, t.UserId, t.Kind, t.Status, t.Subject, t.LastMessageAtUtc,
        t.UserUnread, t.AdminUnread);
}

public sealed record SupportMessageInfo(Guid Id, bool FromAdmin, string Body, DateTime CreatedAt)
{
    public static SupportMessageInfo From(SupportMessage m) => new(m.Id, m.FromAdmin, m.Body, m.CreatedAt);
}
