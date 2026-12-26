using Zenith.Domain.Enums;
namespace Zenith.Application.Common.DTOs.Document;
public class DocumentDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string FileType { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public DocumentStatus Status { get; set; }
    public string? Summary { get; set; }
    public int TotalChunks { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; }
    public string StatusLabel => Status.Label();
    public string FileSizeFormatted => FileSizeBytes < 1024 * 1024
        ? $"{FileSizeBytes / 1024.0:F1} KB"
        : $"{FileSizeBytes / (1024.0 * 1024):F1} MB";
}

/// <summary>🔧 (đợt 63) Nhãn tiếng Việt của trạng thái — một chỗ cho mọi nơi hiện nó. Bảng tìm nhanh từng in thẳng mã "Ready".</summary>
public static class DocumentStatusLabels
{
    public static string Label(this DocumentStatus status) => status switch
    {
        DocumentStatus.Uploading  => "Đang tải lên",
        DocumentStatus.Processing => "Đang xử lý",
        DocumentStatus.Ready      => "Sẵn sàng",
        DocumentStatus.Failed     => "Lỗi",
        _ => "Không xác định"
    };
}
