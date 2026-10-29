namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Luật xử lý HÌNH ẢNH trong tài liệu — phần thuần, không I/O.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// PdfPig chỉ rút được CHỮ. Với một cuốn giáo trình thì mất mát chấp nhận được, nhưng với
/// SLIDE BÀI GIẢNG — thứ sinh viên tải lên nhiều nhất — phần lớn thông tin nằm trong sơ đồ,
/// bảng biểu và hình vẽ. Rút chữ xong còn lại vài dòng tiêu đề rời rạc, và RAG trả lời "tài
/// liệu không đề cập" cho đúng những câu mà tài liệu có đề cập, chỉ là bằng hình.
///
/// ━━ CÁCH LÀM: MÔ TẢ HÌNH THÀNH CHỮ, RỒI ĐÁNH CHỈ MỤC PHẦN CHỮ ĐÓ ━━━━━━━━━━━━━━━━━━━━━
/// Mỗi hình đáng kể được đưa qua một mô hình đọc được ảnh, trả về một đoạn mô tả bằng chữ;
/// đoạn mô tả đó được lưu như một DocumentChunk bình thường.
///
/// Đã cân nhắc phương án dùng embedding ĐA PHƯƠNG THỨC (Cohere Embed v4 nhận ảnh trực tiếp)
/// và loại, vì ba lý do:
///   ① Vector ảnh và vector chữ phải nằm chung một không gian mới so sánh được; trộn hai loại
///      vào cùng một collection là canh bạc về chất lượng truy hồi mà không có cách nào đo.
///   ② Đoạn mô tả bằng chữ ĐỌC ĐƯỢC: nó hiện ra trong trình đọc tài liệu và trong chip nguồn,
///      nên người học kiểm chứng được. Một vector ảnh thì không ai đọc được.
///   ③ Nhánh BM25 của tìm kiếm lai chỉ làm việc với chữ. Mô tả bằng chữ được CẢ HAI nhánh tìm
///      thấy; vector ảnh chỉ được một nhánh.
///
/// ━━ VÌ SAO PHẢI LỌC HÌNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một file trình chiếu 40 trang thường chứa hàng trăm ảnh, mà tuyệt đại đa số là logo trường,
/// đường kẻ trang trí, chấm bullet, nền gradient. Mô tả tất cả nghĩa là hàng trăm lượt gọi mô
/// hình cho một tài liệu (rất chậm, rất tốn) và hàng trăm đoạn rác trong chỉ mục — làm loãng
/// tìm kiếm đúng bằng lượng nhiễu đó. Bộ lọc dưới đây rẻ và hoàn toàn cục bộ.
/// </summary>
public static class DocumentImageRules
{
    /// <summary>Bề rộng/chiều cao tối thiểu (điểm ảnh) để một hình được coi là mang nội dung.</summary>
    public const int MinDimension = 180;

    /// <summary>Tổng số điểm ảnh tối thiểu — chặn những dải trang trí dài mà mảnh dính.</summary>
    public const int MinPixelArea = 60_000;

    /// <summary>
    /// Tỉ lệ cạnh tối đa. Hình dài gấp hơn 6 lần bề ngang gần như luôn là đường kẻ, thanh
    /// tiêu đề hoặc dải trang trí, không phải sơ đồ.
    /// </summary>
    public const double MaxAspectRatio = 6.0;

    /// <summary>Số hình tối đa mô tả cho MỘT tài liệu — chặn trên về thời gian và chi phí.</summary>
    public const int MaxImagesPerDocument = 25;

    /// <summary>Kích thước tệp ảnh tối đa gửi cho mô hình (byte).</summary>
    public const int MaxImageBytes = 4 * 1024 * 1024;

    /// <summary>Mô tả ngắn hơn mức này thì coi như mô hình không thấy gì đáng kể.</summary>
    public const int MinDescriptionLength = 40;

    /// <summary>Tiền tố của đoạn mô tả hình trong chỉ mục.</summary>
    public const string ChunkPrefix = "[Hình ở trang ";

    /// <summary>
    /// Hình này có đáng đưa cho mô hình mô tả không.
    /// </summary>
    public static bool IsWorthDescribing(int width, int height, int byteLength)
    {
        if (width < MinDimension || height < MinDimension) return false;
        if ((long)width * height < MinPixelArea) return false;
        if (byteLength <= 0 || byteLength > MaxImageBytes) return false;

        var ratio = width >= height ? (double)width / height : (double)height / width;
        return ratio <= MaxAspectRatio;
    }

    /// <summary>
    /// Đoán định dạng ảnh từ CHÍNH BYTE ĐẦU TỆP (magic number), không tin phần mở rộng hay
    /// từ điển thuộc tính trong PDF.
    ///
    /// ⚠️ Đây cũng là bộ lọc an toàn quan trọng nhất của cả tính năng: PDF nhúng ảnh theo
    /// nhiều cách, và với những cách lưu MẪU THÔ (chưa nén thành tệp ảnh hoàn chỉnh) thì phải
    /// có một thư viện mã hoá ảnh mới dựng lại được tệp gửi đi. Dự án cố ý KHÔNG thêm thư viện
    /// đó, nên những ảnh dạng ấy đơn giản là bị bỏ qua. Giới hạn này được ghi rõ ở đây để
    /// người đọc mã sau này không tưởng là lỗi.
    ///
    /// Trả null nghĩa là "không nhận dạng được ⇒ bỏ qua".
    /// </summary>
    public static string? DetectMimeType(IReadOnlyList<byte> bytes)
    {
        if (bytes == null || bytes.Count < 12) return null;

        // JPEG: FF D8 FF
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "image/jpeg";

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A) return "image/png";

        return null;
    }

    /// <summary>
    /// Lời nhắc yêu cầu mô hình mô tả hình.
    ///
    /// Hai điểm quan trọng trong cách viết lời nhắc:
    ///   ① ĐÒI CHỮ TRONG HÌNH TRƯỚC TIÊN. Với sơ đồ và bảng biểu, phần chữ (nhãn các khối, tên
    ///      cột, con số) chính là thứ người học sẽ gõ vào ô tìm kiếm sau này. Một mô tả kiểu
    ///      "sơ đồ có bảy khối xếp chồng" thì đẹp nhưng không bao giờ khớp với câu hỏi nào.
    ///   ② CẤM ĐOÁN. Ảnh mờ hoặc ảnh trang trí mà mô hình cố mô tả cho có sẽ đẻ ra nội dung
    ///      không có trong tài liệu — đưa vào chỉ mục là biến chính RAG thành nguồn bịa đặt,
    ///      đúng thứ nó sinh ra để ngăn.
    /// </summary>
    public static string BuildPrompt(string documentTitle, int pageNumber) =>
        "Day la mot hinh anh trich tu tai lieu hoc tap \"" + documentTitle + "\" (trang " + pageNumber + "). " +
        "Hay mo ta noi dung hoc thuat cua hinh bang TIENG VIET, trong 2-4 cau. Yeu cau:\n" +
        "- Ghi lai TOAN BO chu, nhan, ten cot va con so xuat hien trong hinh — day la phan quan trong nhat.\n" +
        "- Neu la so do: neu ro cac thanh phan va quan he giua chung.\n" +
        "- Neu la bang: liet ke cac cot va y nghia tung dong.\n" +
        "- KHONG suy dien, KHONG doan them thong tin khong co trong hinh.\n" +
        "- Neu hinh chi la logo, duong ke, hoa tiet trang tri hoac khong co noi dung hoc thuat nao, " +
        "chi tra ve dung mot tu: BOQUA";

    /// <summary>Mô hình báo hình không có nội dung học thuật.</summary>
    public const string SkipToken = "BOQUA";

    /// <summary>
    /// Đoạn mô tả này có dùng được không. Loại cả trường hợp mô hình trả về đúng từ khoá bỏ
    /// qua lẫn trường hợp nó trả về một câu cụt.
    /// </summary>
    public static bool IsUsableDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return false;

        var text = description.Trim();
        if (text.StartsWith(SkipToken, StringComparison.OrdinalIgnoreCase)) return false;
        if (text.Contains(SkipToken, StringComparison.OrdinalIgnoreCase) && text.Length < 80) return false;

        return text.Length >= MinDescriptionLength;
    }

    /// <summary>
    /// Dựng nội dung đoạn để lưu vào chỉ mục.
    ///
    /// Tiền tố "[Hình ở trang N]" phục vụ hai việc cùng lúc: người học đọc trong trình đọc tài
    /// liệu biết ngay đây là phần mô tả hình chứ không phải văn bản gốc, và khi đoạn này xuất
    /// hiện làm nguồn trích dẫn thì họ hiểu vì sao câu trả lời lại nói tới thứ không có trong
    /// phần chữ. Không có tiền tố, mô tả hình trông y như văn bản trong tài liệu — tức là hệ
    /// thống đang trình bày lời của mô hình như thể đó là lời của tài liệu.
    /// </summary>
    public static string BuildChunkContent(int pageNumber, string description)
        => ChunkPrefix + pageNumber + "] " + description.Trim();
}
