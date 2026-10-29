using Microsoft.AspNetCore.Html;

namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-09-02, đợt 3) Sinh thẻ dùng icon từ sprite SVG (xem Views/Shared/_IconSprite.cshtml).
///
/// Cách dùng trong view:  @Icon.Show("doc")  ·  @Icon.Show("trophy", "icon-lg")
///
/// ━━ VÌ SAO LÀ HÀM C# CHỨ KHÔNG PHẢI PARTIAL VIEW ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một partial cho mỗi lần dùng icon nghĩa là hàng trăm lời gọi Html.PartialAsync — mỗi lời
/// gọi là một lượt tra cứu view và một lần dựng ngữ cảnh render. Icon xuất hiện dày đặc trong
/// điều hướng và thẻ số liệu, nên chi phí đó là thật. Một hàm tĩnh trả về chuỗi HTML cố định
/// thì gần như miễn phí.
///
/// ━━ VÌ SAO PHẢI CÓ DANH SÁCH TÊN HỢP LỆ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hàm này trả về HtmlString, tức nội dung KHÔNG được Razor thoát ký tự — đó là toàn bộ mục
/// đích của nó. Bù lại, mọi thứ ghép vào chuỗi phải chắc chắn an toàn. Tên icon do lập trình
/// viên gõ tay nên rủi ro thấp, nhưng "rủi ro thấp" không phải là "không có": chỉ cần một
/// ngày nào đó ai đó truyền vào một biến lấy từ dữ liệu là mở ra lỗ hổng chèn HTML. Chốt
/// danh sách cho phép thì đóng hẳn khả năng đó, và tiện thể bắt luôn lỗi gõ sai tên icon
/// (gõ sai ⇒ hiện dấu chấm hỏi thấy ngay, thay vì một ô trống im lặng).
/// </summary>
public static class Icon
{
    /// <summary>
    /// Danh sách tên icon có thật trong sprite. THÊM ICON MỚI thì phải thêm cả ở đây, nếu
    /// không nó sẽ không hiện ra.
    /// </summary>
    private static readonly HashSet<string> Available = new(StringComparer.Ordinal)
    {
        "bolt", "doc", "chat", "quiz", "cards", "chart", "trophy", "user", "logout",
        "search", "moon", "sun", "download", "menu", "plus", "play", "trash", "target",
        "clock", "check", "arrow-right", "star", "flame", "upload", "alert", "book",
        "sparkle", "chevron-up", "mic",
        // 🆕 (2026-09-03, đợt 5)
        "shield",     // kiểm chứng bám nguồn
        "note",       // ghi chú trong trình đọc
        "hourglass",  // đề thi thử có đếm ngược
        // 🆕 (2026-10-21, đợt 26)
        "mindmap",    // sơ đồ tư duy tự sinh
        "tutor",      // gia sư AI theo phiên
        "report",     // báo cáo tiến bộ tuần
        "print",      // in / lưu PDF
        // 🆕 (2026-10-22, đợt 27) Tổng quan âm thanh. Từ đợt này mọi hình trong sprite lấy từ Lucide (xem _IconSprite).
        "headphones", "pause", "skip-back", "skip-forward", "volume", "wave",
        // 🆕 (2026-10-22, đợt 28) Giao diện gọn: nút "?" (Hint.Tip), khối "Xem thêm", dải trọng tâm.
        "help", "chevron-down", "lightbulb"
    };

    /// <summary>Icon không tồn tại thì hiện cái này — sai sót lộ ra ngay khi nhìn màn hình.</summary>
    private const string Fallback = "alert";

    /// <param name="name">Tên icon, không kèm tiền tố "i-".</param>
    /// <param name="cssClass">Lớp CSS thêm, ví dụ "icon-lg" hoặc "icon-accent".</param>
    public static IHtmlContent Show(string name, string? cssClass = null)
    {
        var id = Available.Contains(name) ? name : Fallback;

        // Chỉ nhận ký tự chữ, số và gạch nối trong lớp CSS — chặn mọi khả năng thoát ra khỏi
        // thuộc tính class dù danh sách trên đã chặn phần tên.
        var extra = string.IsNullOrWhiteSpace(cssClass)
            ? string.Empty
            : " " + new string(cssClass.Where(c => char.IsLetterOrDigit(c) || c is '-' or ' ').ToArray());

        // viewBox nằm ở ĐÂY chứ không nằm trong sprite: <use> tham chiếu tới một <g>, mà <g>
        // không mang được viewBox. Thiếu dòng này thì icon hiện ra to bằng cả khung 24px gốc
        // và tràn ra khỏi mọi chỗ.
        return new HtmlString(
            $"<svg class=\"icon{extra}\" viewBox=\"0 0 24 24\" aria-hidden=\"true\" focusable=\"false\"><use href=\"#i-{id}\" /></svg>");
    }
}
