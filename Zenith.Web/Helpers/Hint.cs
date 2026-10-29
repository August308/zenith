using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Html;

namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-10-22, đợt 28) NÚT "?" MỞ LỜI GIẢI THÍCH — thay cho những đoạn chữ xám dài nằm sẵn trên trang.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// August góp ý giao diện quá nhiều chữ: mỗi khối đều kèm một hai câu giải thích "vì sao", "tính thế nào".
/// Những câu đó đúng và có ích — nhưng chỉ cho người ĐANG thắc mắc. Người khác phải đọc lướt qua chúng
/// mỗi lần mở trang mới tìm được con số hay cái nút mình cần. Nút "?" giữ nguyên lời giải thích cho ai
/// muốn đọc, và trả lại khoảng trống cho phần chính.
///
/// ━━ CÁCH LÀM: POPOVER API, KHÔNG JAVASCRIPT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// &lt;button popovertarget&gt; + phần tử [popover] là tính năng gốc của trình duyệt (Chrome 114+, Safari 17+,
/// Firefox 125+): bấm mở, bấm ra ngoài hoặc Esc thì đóng, trình đọc màn hình biết nút đang mở/đóng
/// (aria-expanded tự đặt) — không một dòng JS nào, nên CSP không cần nới. Bong bóng neo ngay dưới nút bằng
/// CSS Anchor Positioning (zenith-ui.css mục 5); trình duyệt chưa có tính năng đó thì bong bóng hiện giữa
/// màn hình — vẫn đọc được. Trình duyệt quá cũ không biết [popover] thì chữ hiện thẳng như trước đây.
///
/// ━━ AN TOÀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trả về HtmlString (không thoát ký tự) nên MỌI phần chữ đưa vào đều được mã hoá bằng HtmlEncoder trước
/// khi ghép — gọi với dữ liệu người dùng (tên chủ đề do AI sinh…) vẫn an toàn. Chỉ "\n" thành &lt;br&gt;
/// (tách dòng trước, mã hoá từng dòng sau). Mã phần tử lấy từ một bộ đếm tăng dần dùng chung cả tiến trình: chỉ cần khác nhau
/// trong cùng một trang, và một bộ đếm thì không bao giờ trùng — không cần sinh ngẫu nhiên.
/// </summary>
public static class Hint
{
    private static long _dem;

    // Bộ mã hoá cho phép MỌI dải Unicode: HtmlEncoder.Default chỉ giữ Basic Latin nên chữ tiếng Việt thành
    // hàng loạt &#x1EA1; — vẫn hiển thị đúng nhưng mã nguồn trang phình gấp mấy lần và khó đọc khi gỡ lỗi.
    // Ký tự nguy hiểm (< > & " ') vẫn bị mã hoá như thường.
    private static readonly HtmlEncoder Enc = HtmlEncoder.Create(UnicodeRanges.All);

    /// <param name="text">Lời giải thích (chữ thuần). "\n" để xuống dòng.</param>
    /// <param name="about">Tên thứ được giải thích — đọc cho trình đọc màn hình: "Giải thích: {about}".</param>
    public static IHtmlContent Tip(string text, string? about = null)
    {
        var so = Interlocked.Increment(ref _dem).ToString(CultureInfo.InvariantCulture);
        var id = "tip-" + so;
        var enc = Enc;
        var nhan = enc.Encode(string.IsNullOrWhiteSpace(about) ? "Giải thích" : "Giải thích: " + about);
        // Tách dòng TRƯỚC rồi mã hoá từng dòng — không dựa vào cách bộ mã hoá viết ký tự xuống dòng.
        var noiDung = string.Join("<br />", (text ?? string.Empty).Replace("\r", "").Split('\n').Select(enc.Encode));

        // anchor-name / position-anchor đặt bằng thuộc tính style vì mỗi cặp nút–bong bóng cần một TÊN NEO riêng
        // (CSP của dự án cho phép style nội tuyến; chỉ script nội tuyến mới bị chặn).
        return new HtmlString(
            "<button type=\"button\" class=\"td-tip\" popovertarget=\"" + id + "\" aria-label=\"" + nhan + "\" title=\"" + nhan + "\" style=\"anchor-name:--" + id + "\">"
            + "<svg class=\"icon\" viewBox=\"0 0 24 24\" aria-hidden=\"true\" focusable=\"false\"><use href=\"#i-help\" /></svg></button>"
            + "<span id=\"" + id + "\" popover class=\"td-tip-pop\" role=\"note\" style=\"position-anchor:--" + id + "\">" + noiDung + "</span>");
    }
}
