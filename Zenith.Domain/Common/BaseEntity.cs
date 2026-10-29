namespace Zenith.Domain.Common;

/// <summary>
/// Entity gốc cho tất cả domain entities.
/// Dùng Guid thay int để tránh enumeration attack và dễ merge data sau này.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
