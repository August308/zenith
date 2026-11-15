using System.Text.RegularExpressions;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-11-11, đợt 40) TÊN CHO MỘT CUỘC HỘI THOẠI, lấy từ câu hỏi đầu tiên.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi phiên mới đều mang tên mặc định "Cuộc hội thoại mới" (ChatSession.Title) và không chỗ nào đổi tên đó,
/// nên cột hội thoại ở trang Hỏi tài liệu là một dãy dòng giống hệt nhau — muốn tìm lại cuộc đã hỏi về TCP thì
/// phải bấm thử từng dòng (rà giao diện đợt 40: hai phiên cùng tên nằm cạnh nhau). Tên lấy từ câu hỏi đầu là
/// cách các trợ lý chat quen thuộc vẫn làm, và không tốn thêm lượt gọi AI nào.
///
/// Chỉ đổi khi tên còn là mặc định (<see cref="Default"/>): phiên Socratic ("Học kiểu Socratic") và phiên khoá
/// học ("Khoá: …") đã có tên mang nghĩa, ghi đè là mất thông tin.
/// </summary>
public static class ChatTitle
{
    /// <summary>Tên mặc định — PHẢI khớp giá trị khởi tạo của ChatSession.Title và chuỗi trong ChatRepository.</summary>
    public const string Default = "Cuộc hội thoại mới";

    /// <summary>Đủ ngắn để vừa một dòng của cột hội thoại 280px mà vẫn đọc ra câu hỏi về cái gì.</summary>
    public const int MaxChars = 60;

    private static readonly Regex KhoangTrang = new(@"\s+", RegexOptions.Compiled);

    /// <summary>
    /// Tên phiên từ câu hỏi: gộp khoảng trắng / xuống dòng thành một dấu cách, cắt ở RANH GIỚI TỪ gần
    /// <see cref="MaxChars"/> nhất rồi thêm "…". Câu rỗng ⇒ trả về <see cref="Default"/>.
    /// </summary>
    public static string FromQuestion(string? question)
    {
        if (string.IsNullOrWhiteSpace(question)) return Default;
        var gon = KhoangTrang.Replace(question.Trim(), " ");
        if (gon.Length <= MaxChars) return gon;

        // Cắt ở dấu cách cuối cùng trước giới hạn — cắt giữa từ ("Giao thức TC…") trông như lỗi. Từ đầu tiên đã dài
        // quá nửa giới hạn (một đường dẫn, một chuỗi mã) thì đành cắt cứng.
        var cat = gon.LastIndexOf(' ', MaxChars);
        if (cat < MaxChars / 2) cat = MaxChars;
        return gon[..cat].TrimEnd(' ', ',', ';', ':', '-', '–') + "…";
    }

    /// <summary>Có nên đặt tên mới cho phiên đang mang tên <paramref name="currentTitle"/> không.</summary>
    public static bool ShouldRename(string? currentTitle)
        => string.IsNullOrWhiteSpace(currentTitle) || string.Equals(currentTitle.Trim(), Default, StringComparison.Ordinal);
}
