namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// 🆕 (2026-08-25) Rút text thuần từ file tài liệu (PDF/DOCX; từ đợt 23 thêm PPTX) — dùng chung
/// cho cả DocumentProcessingJob (chunk + embed) lẫn GenerateQuiz/GenerateFlashcards.
/// </summary>
public interface IDocumentTextExtractor
{
    Task<string> ExtractTextAsync(Stream fileStream, string fileType, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Như <see cref="ExtractTextAsync"/> nhưng trả kèm SỐ TRANG (số
    /// slide với PPTX; 0 với DOCX — định dạng này không có khái niệm trang cố định). Số trang
    /// là thứ cho phép nhận ra PDF quét: nhiều trang mà gần như không có chữ — xem
    /// ExtractionQuality.
    /// </summary>
    Task<DocumentExtraction> ExtractAsync(Stream fileStream, string fileType, CancellationToken ct = default);
}

/// <param name="PageCount">Số trang (PDF) / số slide (PPTX). 0 = định dạng không có trang.</param>
public sealed record DocumentExtraction(string Text, int PageCount);
