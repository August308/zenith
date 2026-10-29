namespace Zenith.Domain.Enums;

/// <summary>
/// Vai trò của tin nhắn trong ChatSession.
/// ♻️ EduRAG: RagChatMessage.Role string → Zenith: enum type-safe hơn.
/// </summary>
public enum MessageRole
{
    User      = 0,
    Assistant = 1,
    System    = 2
}
