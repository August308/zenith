namespace Zenith.Application.Common.DTOs.Chat;
public class SendMessageDto
{
    public Guid SessionId { get; set; }
    public Guid? DocumentId { get; set; }
    public string Content { get; set; } = string.Empty;
}