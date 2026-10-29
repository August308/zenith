namespace Zenith.Application.Common.DTOs.Document;

/// <summary>
/// DTO nhận thông tin upload từ Controller.
/// Application layer không reference IFormFile trực tiếp.
/// Controller sẽ convert IFormFile → Stream trước khi tạo DTO này.
/// </summary>
public class UploadDocumentDto
{
    public string Title { get; set; } = string.Empty;
    public Stream FileStream { get; set; } = Stream.Null;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
}