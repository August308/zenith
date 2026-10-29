namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Một hình ảnh rút được từ tài liệu.
/// </summary>
/// <param name="PageNumber">Số trang chứa hình, bắt đầu từ 1 — để ghi vào nhãn đoạn mô tả.</param>
/// <param name="Bytes">Nội dung tệp ảnh HOÀN CHỈNH (JPEG hoặc PNG), sẵn sàng gửi cho mô hình.</param>
/// <param name="MimeType">"image/jpeg" hoặc "image/png".</param>
public readonly record struct DocumentImage(
    int PageNumber,
    IReadOnlyList<byte> Bytes,
    string MimeType,
    int Width,
    int Height);

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Rút hình ảnh từ tài liệu, để mô tả thành chữ rồi đánh chỉ mục.
///
/// Xem <see cref="Zenith.Application.Features.Documents.DocumentImageRules"/> để biết vì sao
/// tính năng này cần thiết (tóm tắt: với slide bài giảng, phần lớn thông tin nằm trong sơ đồ
/// và bảng biểu, mà PdfPig chỉ rút được chữ).
///
/// Tách thành interface riêng thay vì nhồi vào IDocumentTextExtractor: hai việc có thể hỏng
/// độc lập, và rút hình là việc ĐƯỢC PHÉP thất bại hoàn toàn mà không ảnh hưởng gì tới đường
/// xử lý chính. Gộp chung thì một lỗi khi đọc ảnh sẽ kéo theo mất luôn phần chữ.
/// </summary>
public interface IDocumentImageExtractor
{
    /// <summary>
    /// Trả về các hình có thể gửi cho mô hình. KHÔNG BAO GIỜ ném lỗi: định dạng lạ, tài liệu
    /// hỏng hay không có hình nào đều cho ra danh sách rỗng.
    /// </summary>
    Task<IReadOnlyList<DocumentImage>> ExtractImagesAsync(
        Stream fileStream, string fileType, int maxImages, CancellationToken ct = default);
}
