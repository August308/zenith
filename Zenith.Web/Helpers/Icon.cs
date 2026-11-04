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
        "help", "chevron-down", "lightbulb",
        // 🆕 (2026-10-26, đợt 30) có sẵn trong sprite từ đợt 30 nhưng chưa từng được mở ở đây.
        "arrow-left", "x", "bell",
        // 🆕 (2026-11-04, đợt 36) thay emoji còn sót — xem ghi chú đầu _IconSprite.cshtml.
        "eye", "eye-off", "key", "lock", "mail", "inbox", "users", "graduation", "swords", "gamepad", "calendar",
        "repeat", "trend-up", "trend-down", "sprout", "flask", "archive", "folder", "pencil", "send", "info", "medal",
        "party", "megaphone", "compass", "activity", "clipboard", "timer", "rocket", "map", "lifebuoy", "volume-x",
        "sliders", "ban", "handshake", "minus", "arrow-up", "arrow-down", "pin", "wifi-off", "clapperboard", "eraser",
        "layers", "seat", "stop"
    };

    /// <summary>
    /// 🆕 (2026-11-04, đợt 36) Emoji → tên icon trong sprite.
    /// Tầng Application vẫn trả emoji trong các trường Icon (hoạt động gần đây, việc hôm nay, huy hiệu, thông báo,
    /// kết quả tìm kiếm) — đó là dữ liệu có test bao quanh và đã lưu sẵn trong CSDL. Đổi ở đó là sửa hàng chục test
    /// chỉ vì chuyện trình bày, nên đổi ở ĐÂY: view gọi Icon.Emoji(x.Icon) thay cho in thẳng x.Icon.
    /// Bản JS của cùng bảng này là zIconOf() trong zenith.js — thêm emoji mới thì thêm ở cả hai nơi.
    /// </summary>
    private static readonly Dictionary<string, string> FromEmoji = new(StringComparer.Ordinal)
    {
        ["📄"] = "doc", ["📃"] = "doc", ["📑"] = "doc", ["📘"] = "book", ["📕"] = "book", ["📙"] = "book", ["📗"] = "book",
        ["📖"] = "book", ["📚"] = "book", ["📝"] = "note", ["✏️"] = "pencil", ["✏"] = "pencil", ["🗂"] = "cards",
        ["🗂️"] = "cards", ["🃏"] = "cards", ["🧠"] = "quiz", ["❓"] = "help", ["🎯"] = "target", ["📊"] = "chart",
        ["📈"] = "trend-up", ["📉"] = "trend-down", ["⚡"] = "bolt", ["🔥"] = "flame", ["⏰"] = "clock", ["⏳"] = "hourglass",
        ["⌛"] = "hourglass", ["⏱️"] = "timer", ["⏱"] = "timer", ["🗓"] = "calendar", ["🗓️"] = "calendar", ["📅"] = "calendar",
        ["🎓"] = "graduation", ["🏆"] = "trophy", ["🥇"] = "medal", ["🥈"] = "medal", ["🥉"] = "medal", ["🏅"] = "medal",
        ["💯"] = "trophy", ["⭐"] = "star", ["🌟"] = "star", ["✨"] = "sparkle", ["🎉"] = "party", ["🌱"] = "sprout",
        ["💬"] = "chat", ["✉️"] = "mail", ["✉"] = "mail", ["📧"] = "mail", ["📨"] = "mail", ["📬"] = "inbox", ["📥"] = "inbox",
        ["🛟"] = "lifebuoy", ["💡"] = "lightbulb", ["⚠️"] = "alert", ["⚠"] = "alert", ["🚨"] = "alert", ["❌"] = "x",
        ["✅"] = "check", ["✔️"] = "check", ["👋"] = "user", ["👥"] = "users", ["🧑‍🏫"] = "tutor", ["⚔️"] = "swords",
        ["⚔"] = "swords", ["🎮"] = "gamepad", ["🔑"] = "key", ["🔒"] = "lock", ["🔐"] = "lock", ["👁"] = "eye",
        ["🔍"] = "search", ["🔎"] = "search", ["📌"] = "pin", ["📣"] = "megaphone", ["🧭"] = "compass", ["🧪"] = "flask",
        ["🗃"] = "archive", ["🗃️"] = "archive", ["📂"] = "folder", ["📁"] = "folder", ["🔁"] = "repeat", ["🚀"] = "rocket",
        ["🗺️"] = "map", ["📋"] = "clipboard", ["🎧"] = "headphones", ["🛡"] = "shield", ["🛡️"] = "shield", ["🔔"] = "bell",
        ["👤"] = "user", ["🎖"] = "medal", ["🎖️"] = "medal", ["✍️"] = "pencil", ["✍"] = "pencil", ["⚖️"] = "activity", ["⚖"] = "activity"
    };

    /// <summary>
    /// Vẽ icon ứng với một emoji lấy từ dữ liệu. Emoji lạ (dữ liệu cũ, emoji mới chưa có trong bảng) hiện "sparkle"
    /// chứ KHÔNG in lại emoji: thà một dấu sao trung tính còn hơn một hình nhiều màu lạc giữa giao diện đơn sắc.
    /// </summary>
    public static IHtmlContent Emoji(string? emoji, string? cssClass = null)
    {
        var key = (emoji ?? string.Empty).Trim();
        return Show(FromEmoji.TryGetValue(key, out var ten) ? ten : "sparkle", cssClass);
    }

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
