using System.IO.Compression;

namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Chặn "bom nén" trong DOCX/PPTX. Hai định dạng này là tệp ZIP: giới hạn 20 MB lúc tải lên chỉ đo phần ĐÃ
/// NÉN, còn một tệp 820 KB có thể bung ra 282 MB và ba tệp như vậy cùng lúc làm máy chủ 512 MB bị hệ điều hành tắt.
///
/// Đọc dung lượng thật từ bảng thư mục của ZIP — KHÔNG giải nén gì. Con số trong bảng do người gửi ghi, nhưng khai gian không qua
/// được: .NET dừng giải nén đúng ở số byte đã khai (xem test RutChu_KhaiGianDungLuong).
///
/// Hai ngưỡng vì hai loại nội dung tốn bộ nhớ khác nhau. Ảnh và tệp nhúng không được nạp vào bộ nhớ nên tính chung một trần rộng.
/// Phần XML thì dựng thành cây đối tượng, tốn gấp 10–20 lần dung lượng chữ (đo với cả cây document.xml: 20 MB XML ⇒ 430–490 MB),
/// nên trần 100 MB cho mọi thứ là KHÔNG đủ chặt. Tệp thật còn rất xa: báo cáo đồ án 50 trang có khoảng 0,6 MB XML.
/// </summary>
public static class OpenXmlLimits
{
    public const long MaxTotalBytes = 100L * 1024 * 1024;
    public const long MaxXmlBytes = 15L * 1024 * 1024;

    public const string QuaLon = "Tệp này sau khi giải nén quá lớn nên hệ thống không xử lý được. Hãy tách tài liệu thành vài phần nhỏ rồi tải lên lại.";

    /// <summary>
    /// Lời báo nếu gói vượt ngưỡng; null nếu ổn hoặc không mở được như một tệp ZIP (tệp hỏng đã có đường báo riêng ở bước rút chữ).
    /// Trả con trỏ luồng về chỗ cũ.
    /// </summary>
    public static string? Kiem(Stream stream)
    {
        if (!stream.CanSeek) return null;
        var viTriCu = stream.Position;
        try
        {
            stream.Position = 0;
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            long tong = 0, xml = 0;
            foreach (var muc in zip.Entries)
            {
                tong += muc.Length;
                if (muc.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    || muc.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) xml += muc.Length;
                if (tong > MaxTotalBytes || xml > MaxXmlBytes) return QuaLon;
            }
            return null;
        }
        catch (InvalidDataException) { return null; }
        finally { stream.Position = viTriCu; }
    }
}
