using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Documents;

namespace Zenith.Infrastructure.Services.Documents;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Rút hình ảnh từ PDF bằng PdfPig.
///
/// ━━ GIỚI HẠN CÓ CHỦ Ý: CHỈ LẤY ẢNH ĐÃ LÀ TỆP HOÀN CHỈNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// PDF nhúng ảnh theo nhiều cách. Có hai nhóm:
///   • Ảnh đã là một TỆP hoàn chỉnh (JPEG qua bộ lọc DCTDecode, PNG nhúng nguyên khối) —
///     byte thô lấy ra là dùng được ngay.
///   • Ảnh lưu dưới dạng MẪU ĐIỂM ẢNH THÔ (FlateDecode, CCITTFax…) — muốn gửi đi phải tự mã
///     hoá lại thành PNG/JPEG, tức là cần một thư viện xử lý ảnh.
///
/// Bản này chỉ xử lý nhóm thứ nhất, nhận diện bằng CHÍNH BYTE ĐẦU TỆP (magic number) chứ
/// không tin từ điển thuộc tính trong PDF. Nhóm thứ hai bị bỏ qua trong im lặng.
///
/// Vì sao chấp nhận: thêm một thư viện xử lý ảnh là thêm một phụ thuộc nặng, thêm bề mặt lỗi
/// khi giải mã dữ liệu do người dùng tải lên, và mở rộng phạm vi của một tính năng vốn đã là
/// phần "nếu có thì tốt". Trong thực tế, ảnh chụp màn hình và sơ đồ trong slide bài giảng —
/// đúng đối tượng tính năng này nhắm tới — gần như luôn là JPEG hoặc PNG nhúng nguyên khối.
///
/// Giới hạn này được ghi rõ ở đây để người đọc mã sau này biết đó là quyết định, không phải lỗi.
/// </summary>
public class PdfImageExtractor : IDocumentImageExtractor
{
    private readonly ILogger<PdfImageExtractor> _logger;
    public PdfImageExtractor(ILogger<PdfImageExtractor> logger) { _logger = logger; }

    public Task<IReadOnlyList<DocumentImage>> ExtractImagesAsync(
        Stream fileStream, string fileType, int maxImages, CancellationToken ct = default)
    {
        var result = new List<DocumentImage>();

        // DOCX chưa hỗ trợ: ảnh trong DOCX nằm ở phần đính kèm của gói OpenXml, đường đọc
        // hoàn toàn khác. Trả rỗng thay vì ném lỗi — bên gọi coi như tài liệu không có hình.
        if (!string.Equals(fileType, "pdf", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<IReadOnlyList<DocumentImage>>(result);

        try
        {
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(fileStream);
            var pageNumber = 0;

            foreach (var page in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                pageNumber++;

                // Một trang hỏng KHÔNG được làm mất hình của những trang còn lại — PDF do
                // người dùng tải lên thì hỏng cục bộ là chuyện thường.
                //
                // 🔧 (2026-09-03) PHẢI .ToList() NGAY TRONG try.
                // page.GetImages() trả IEnumerable LƯỜI: lời gọi này gần như không làm gì,
                // việc giải mã thật chỉ xảy ra lúc foreach ở dưới. Bản trước bắt lỗi quanh
                // đúng dòng không bao giờ ném, nên một trang hỏng sẽ nhảy thẳng ra catch tổng
                // ở cuối hàm và làm MẤT HÌNH CỦA MỌI TRANG SAU — đúng điều đoạn chú thích
                // ngay trên nói là muốn tránh. Vật chất hoá tại đây thì lỗi rơi đúng chỗ.
                IReadOnlyList<UglyToad.PdfPig.Content.IPdfImage> images;
                try { images = page.GetImages().ToList(); }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Không đọc được hình ở trang {Page}, bỏ qua trang này", pageNumber);
                    continue;
                }

                foreach (var image in images)
                {
                    if (result.Count >= maxImages) break;

                    try
                    {
                        // 🔧 (2026-09-02) IPdfImage.RawBytes của PdfPig 0.1.9 là ReadOnlySpan<byte>,
                        // KHÔNG phải IReadOnlyList<byte>. Span là ref struct: không có .Count
                        // (chỉ có .Length), không gán được vào trường của một struct thường, và
                        // không sống qua ranh giới await. Nên phải sao ra mảng NGAY tại đây —
                        // và đằng nào cũng phải sao, vì mảng byte này còn được giữ lại để gửi
                        // cho mô hình sau khi vòng lặp đã đi qua trang khác.
                        var span = image.RawBytes;
                        if (span.IsEmpty) continue;

                        var bytes = span.ToArray();   // byte[] có cài IReadOnlyList<byte>

                        var mime = DocumentImageRules.DetectMimeType(bytes);
                        if (mime == null) continue;   // mẫu thô — xem chú thích đầu lớp

                        var width = image.WidthInSamples;
                        var height = image.HeightInSamples;
                        if (!DocumentImageRules.IsWorthDescribing(width, height, bytes.Length)) continue;

                        result.Add(new DocumentImage(pageNumber, bytes, mime, width, height));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Bỏ qua một hình lỗi ở trang {Page}", pageNumber);
                    }
                }

                if (result.Count >= maxImages) break;
            }
        }
        catch (Exception ex)
        {
            // Cả tệp không mở được ⇒ trả những gì đã lấy được (thường là rỗng). Đường xử lý
            // chính vẫn chạy bình thường với phần chữ.
            _logger.LogWarning(ex, "Không rút được hình từ PDF — bỏ qua phần hình, vẫn xử lý phần chữ");
        }

        return Task.FromResult<IReadOnlyList<DocumentImage>>(result);
    }
}
