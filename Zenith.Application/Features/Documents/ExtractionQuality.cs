namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Đánh giá KẾT QUẢ RÚT CHỮ của một tài liệu trước khi đem đi đánh chỉ
/// mục — hàm thuần.
///
/// ━━ LỖI IM LẶNG NÓ CHẶN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// PDF quét (ảnh chụp trang giấy) không có lớp chữ. PdfPig rút ra chuỗi rỗng hoặc vài ký tự
/// rác, và trước đợt 23 quy trình vẫn chạy tiếp như không: 0 đoạn, tóm tắt = tên tệp, trạng
/// thái "Sẵn sàng". Người học thấy tài liệu xanh, hỏi câu nào AI cũng đáp "chưa tìm thấy nội
/// dung", sinh quiz thì ra câu hỏi bịa từ cái tên tệp — và không có dòng nào nói vì sao.
/// Đây là ca hỏng hay gặp nhất với tài liệu tiếng Việt (giáo trình chụp lại).
///
/// Zenith KHÔNG nhận dạng chữ trong ảnh (OCR) — ngoài phạm vi đồ án. Việc làm được, và đáng
/// làm, là nói thẳng với người học tệp này là bản quét và chỉ cách chuyển nó thành tệp có chữ.
/// </summary>
public static class ExtractionQuality
{
    /// <summary>
    /// Dưới ngần này chữ cái/chữ số trên MỖI TRANG (tính trung bình) thì coi là bản quét.
    ///
    /// Một trang giáo trình thật có 1 500–3 000 ký tự; một slide thưa chữ cũng 80–300. Bản quét
    /// cho ra 0, hoặc vài ký tự từ số trang / dấu mờ mà phần mềm quét chèn vào. Đặt 25 — rất
    /// thấp — có chủ ý: từ chối nhầm một bộ slide toàn hình (vẫn dùng được nhờ bước mô tả hình)
    /// tệ hơn nhiều so với để lọt một bản quét có sẵn vài dòng chữ.
    /// </summary>
    public const int MinLettersPerPdfPage = 25;

    /// <summary>Tổng số chữ tối thiểu để một tài liệu có gì đó mà hỏi. Áp dụng cho mọi loại tệp.</summary>
    public const int MinLettersTotal = 100;

    public enum TextQuality
    {
        Ok,
        /// <summary>Gần như không có chữ nào (tệp trống, hoặc chỉ gồm hình).</summary>
        NoText,
        /// <summary>PDF nhiều trang mà mỗi trang gần như không có chữ ⇒ bản quét.</summary>
        LikelyScannedPdf
    }

    /// <summary>Đếm chữ cái và chữ số — không tính khoảng trắng, dấu câu, ký tự điều khiển.</summary>
    public static int CountLetters(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var dem = 0;
        foreach (var c in text)
            if (char.IsLetterOrDigit(c)) dem++;
        return dem;
    }

    public static TextQuality Assess(string? fileType, string? text, int pageCount)
    {
        var soChu = CountLetters(text);
        var laPdf = string.Equals(fileType, "pdf", StringComparison.OrdinalIgnoreCase);

        // Xét "bản quét" TRƯỚC "không có chữ": một PDF 40 trang rút được 30 ký tự là bản quét,
        // và lời hướng dẫn cho bản quét (dùng công cụ OCR) hữu ích hơn câu "tệp không có chữ".
        if (laPdf && pageCount > 0 && soChu < (long)pageCount * MinLettersPerPdfPage)
            return TextQuality.LikelyScannedPdf;

        return soChu < MinLettersTotal ? TextQuality.NoText : TextQuality.Ok;
    }

    /// <summary>Lời giải thích cho người học. null khi tài liệu ổn.</summary>
    public static string? Explain(TextQuality verdict, string? fileType, int pageCount, int letters) => verdict switch
    {
        TextQuality.LikelyScannedPdf =>
            $"PDF này có vẻ là BẢN QUÉT (ảnh chụp trang giấy): {pageCount} trang nhưng chỉ đọc được {letters} ký tự chữ. " +
            "Zenith chưa nhận dạng được chữ trong ảnh. Cách xử lý: mở tệp bằng công cụ có nhận dạng chữ (OCR) — ví dụ tải lên " +
            "Google Drive rồi chọn \"Mở bằng Google Tài liệu\", hoặc dùng \"Nhận dạng văn bản\" trong Adobe Acrobat — lưu lại " +
            "thành PDF hoặc DOCX có chữ bôi đen được, rồi tải lên lại.",

        TextQuality.NoText =>
            $"Không đọc được chữ nào đáng kể trong tệp {(fileType ?? "").ToUpperInvariant()} này (chỉ {letters} ký tự). " +
            "Tệp có thể đang trống, chỉ gồm hình ảnh, hoặc được bảo vệ chống sao chép. Hãy thử một tệp có chữ bôi đen được.",

        _ => null
    };
}
