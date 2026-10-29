using System.Globalization;
using System.Text;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) LỌC NHÃN CHỦ ĐỀ RỖNG NGHĨA khỏi phân tích điểm yếu.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chủ đề của câu hỏi do AI đặt lúc sinh quiz, và AI hay lấy luôn TIÊU ĐỀ MỤC của tài liệu: "Thông tin tài liệu",
/// "Mục lục", "Giới thiệu". Ảnh trang Phân tích August gửi ngày 25/10 có đúng "Thông tin tài liệu 33%" nằm trong
/// danh sách việc cần làm — người học bị bảo "đọc lại phần Thông tin tài liệu", một thứ không có gì để học. Nhãn
/// kiểu đó không phải KHÁI NIỆM nên không thể là điểm yếu: bỏ khỏi chẩn đoán (câu hỏi vẫn còn, điểm quiz không
/// đổi). Từ đợt này prompt sinh quiz cũng dặn AI đặt chủ đề là khái niệm (GeminiAiService).
///
/// Danh sách CỐ Ý ngắn và so khớp TOÀN BỘ nhãn (hoặc tiền tố rõ ràng): lọc rộng tay là xoá nhầm chủ đề thật —
/// "Tổng quan hệ thống" là nội dung thật của một môn Phân tích thiết kế, còn "Tổng quan" trơn thì không.
/// </summary>
public static class TopicFilter
{
    private static readonly HashSet<string> RongNghia = new(StringComparer.Ordinal)
    {
        "general", "chung", "khac", "other", "misc",
        "thong tin tai lieu", "thong tin chung", "thong tin", "tai lieu",
        "muc luc", "gioi thieu", "tong quan", "mo dau", "loi noi dau", "loi mo dau", "loi cam on",
        "ket luan", "tom tat", "phu luc", "tai lieu tham khao", "danh muc", "danh muc tu viet tat",
        "introduction", "overview", "summary", "conclusion", "references", "appendix", "table of contents",
    };

    private static readonly string[] TienToRongNghia =
    {
        "thong tin tai lieu", "muc luc", "tai lieu tham khao", "phu luc", "loi noi dau", "loi cam on", "danh muc",
    };

    /// <summary>Nhãn không phải khái niệm học được (tiêu đề hành chính của tài liệu, nhãn chung chung).</summary>
    public static bool IsMeaningless(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic)) return true;
        var k = KhongDau(TopicCanonicalizer.Key(topic));
        if (k.Length == 0) return true;
        if (RongNghia.Contains(k)) return true;
        return TienToRongNghia.Any(t => k.StartsWith(t + " ", StringComparison.Ordinal));
    }

    /// <summary>Bỏ dấu tiếng Việt để so khớp "Mục lục" = "Muc luc" = "MỤC LỤC" (nhãn do AI đặt, có khi có dấu có khi không).</summary>
    private static string KhongDau(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).Replace('đ', 'd').Replace('Đ', 'd');
    }
}
