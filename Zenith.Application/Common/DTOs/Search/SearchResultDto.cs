namespace Zenith.Application.Common.DTOs.Search;

/// <summary>🆕 (2026-08-25) DTO cho kết quả tìm kiếm tổng hợp (⌘K modal) — gộp Document/Quiz/Flashcard.</summary>
public class SearchResultDto
{
    public string Type { get; set; } = string.Empty;      // "document" | "quiz" | "flashcard"
    public string Icon { get; set; } = string.Empty;       // emoji hiển thị trong dropdown
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string Url { get; set; } = string.Empty;
}
