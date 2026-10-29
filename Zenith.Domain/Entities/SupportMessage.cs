using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>🆕 (2026-09-12, đợt 10) Một tin trong <see cref="SupportThread"/>.</summary>
public class SupportMessage : BaseEntity
{
    public Guid ThreadId { get; set; }
    public Guid SenderId { get; set; }

    /// <summary>Lưu sẵn thay vì tra vai trò người gửi lúc hiển thị: người gửi có thể bị thu quyền Admin sau đó, tin cũ vẫn phải hiện là "Admin trả lời".</summary>
    public bool FromAdmin { get; set; }
    public string Body { get; set; } = string.Empty;
}
