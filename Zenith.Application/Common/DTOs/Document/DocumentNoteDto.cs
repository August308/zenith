namespace Zenith.Application.Common.DTOs.Document;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Một ghi chú để hiển thị trong trình đọc.
/// </summary>
public class DocumentNoteDto
{
    public Guid Id { get; set; }
    public int ChunkIndex { get; set; }
    public string SelectedText { get; set; } = string.Empty;

    /// <summary>Đoạn xem trước đã cắt ở ranh giới từ — dựng sẵn ở tầng Application để view
    /// không phải chứa logic cắt chuỗi.</summary>
    public string Preview { get; set; } = string.Empty;

    public string? Content { get; set; }
    public string ColorTag { get; set; } = "vang";
    public string ColorLabel { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Đoạn mà ghi chú neo vào có còn tồn tại không.
    ///
    /// Tài liệu được đánh chỉ mục lại có thể cho ra ít đoạn hơn, khiến ChunkIndex cũ nằm ngoài
    /// phạm vi. Ghi chú KHÔNG bị xoá trong trường hợp đó — nó vẫn hiện trong danh sách, chỉ
    /// mất khả năng nhảy tới đoạn. Giao diện dùng cờ này để tắt liên kết thay vì dẫn người
    /// dùng tới một trang trống.
    /// </summary>
    public bool AnchorStillValid { get; set; } = true;
}
