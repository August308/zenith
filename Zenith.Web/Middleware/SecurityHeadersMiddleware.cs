using Zenith.Web.Helpers;

namespace Zenith.Web.Middleware;

/// <summary>
/// 🆕 (2026-08-29) NF-S-04 — Content Security Policy + các security header tiêu chuẩn.
/// 🔧 (2026-09-04, đợt 6) Nâng lên CSP có NONCE cho thẻ script.
///
/// ━━ TÌNH TRẠNG TRƯỚC ĐỢT 6 ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chính sách cũ cho phép <c>script-src 'unsafe-inline'</c>, nghĩa là: kẻ tấn công chèn được
/// một thẻ &lt;script&gt; vào trang thì trình duyệt CHẠY nó. Đó chính là dạng XSS phổ biến
/// nhất, và CSP cũ không chặn được nó chút nào. Lý do khi đó là có thật: giao diện có 44
/// thuộc tính xử lý sự kiện nội tuyến (onclick, oninput…) và 17 khối script nội tuyến; siết
/// thẳng lên nonce sẽ giết sạch chúng.
///
/// ━━ CÁCH GIẢI QUYẾT: TÁCH -elem VÀ -attr ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// CSP cấp 3 tách <c>script-src</c> thành hai chỉ thị con cho đúng tình huống này:
///   • <c>script-src-elem</c> — chi phối THẺ &lt;script&gt;
///   • <c>script-src-attr</c> — chi phối THUỘC TÍNH xử lý sự kiện (onclick…)
/// Nhờ vậy siết được phần nguy hiểm mà không phải viết lại 44 chỗ:
///   script-src-elem 'self' 'nonce-XXXX'                  ⟶ thẻ script lạ bị CHẶN
///   script-src-attr 'unsafe-inline'                      ⟶ onclick sẵn có vẫn chạy
///
/// ━━ 🔧 (2026-09-20, đợt 17) ĐÃ ĐÓNG PHẦN CÒN HỞ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chỗ hở mà đợt 6 nêu ra — "kẻ tấn công chèn được HTML vẫn chèn được một thuộc tính onclick
/// và nó sẽ chạy" — nay đã bịt: toàn bộ 31 thuộc tính onclick còn lại đã chuyển sang
/// data-act, xử lý bằng MỘT bộ định tuyến sự kiện ở cuối zenith.js. Dòng
/// <c>script-src-attr 'unsafe-inline'</c> đã được xoá đúng như đợt 6 dự liệu.
///
/// Điều này làm CSP thực sự có tác dụng chống XSS, chứ không còn là nửa lớp bảo vệ: kẻ tấn
/// công chèn được chữ vào trang giờ không có đường nào biến nó thành mã chạy được — thẻ
/// script bị nonce chặn, thuộc tính sự kiện bị script-src-attr 'none' chặn. Chuyện này đáng
/// giá nhất ngay sau đợt 16, vốn vừa phải vá một lỗi XSS lưu trữ nhắm vào Admin.
///
/// ⚠️ ĐIỀU KIỆN để dòng bên dưới còn đúng: KHÔNG được thêm onclick/oninput/onchange nội tuyến
/// trở lại. Thêm vào thì nút đó sẽ im lặng không phản ứng — trình duyệt chặn và chỉ ghi một
/// dòng vào console. Dùng data-act, xem hướng dẫn ở cuối zenith.js.
///
/// ━━ VÌ SAO VẪN GIỮ script-src (KHÔNG HẬU TỐ) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trình duyệt CŨ không hiểu -elem/-attr sẽ bỏ qua hai dòng đó và dùng <c>script-src</c>.
/// Bỏ dòng dự phòng ấy đi thì trên trình duyệt cũ chính sách rơi về <c>default-src 'self'</c>
/// — CHẶT HƠN chứ không lỏng hơn, nhưng chặt tới mức HỎNG: mọi khối script nội tuyến (có nonce,
/// mà trình duyệt cũ không hiểu nonce) chết theo. Dòng dự phòng ở đây là để trình duyệt cũ vẫn
/// DÙNG ĐƯỢC, không phải để an toàn hơn.
/// (🔧 đợt 42: bản cũ của đoạn này còn nhắc "không còn cdnjs/jsdelivr nên SignalR và Chart.js không tải
///  được" — nay hai thư viện đó đã tự lưu trong wwwroot/lib nên lý do ấy không còn, xem dưới.)
///
/// Trình duyệt MỚI thì -elem/-attr THẮNG, nên 'unsafe-inline' trong dòng dự phòng hoàn toàn
/// không làm yếu chính sách thực tế đang áp dụng.
/// (Chú thích đầu tiên ở đây viết ngược — nó bảo bỏ dòng này đi thì chính sách "lỏng hơn".
///  Sai, và cái sai đó sẽ dẫn người sau tới kết luận rằng default-src mới là đường dễ dãi.)
///
/// ━━ 🔧 (2026-11-17, đợt 42) KHÔNG CÒN NGUỒN BÊN NGOÀI NÀO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// SignalR (trước tải từ cdnjs) và Chart.js (trước tải từ jsdelivr) nay tự lưu trong wwwroot/lib; phông chữ đã tự lưu
/// từ đợt 27. Rà toàn bộ Views + wwwroot: không còn thẻ nào trỏ tới cdnjs.cloudflare.com, cdn.jsdelivr.net,
/// fonts.googleapis.com hay fonts.gstatic.com ⇒ bỏ cả bốn khỏi chính sách. Để lại một nguồn không dùng tới là để
/// sẵn một chỗ cho mã lạ: ai chèn được thẻ script trỏ tới thư viện cũ có lỗ hổng trên CDN đó thì trình duyệt vẫn
/// chạy. Ngoại lệ duy nhất còn lại: ảnh từ res.cloudinary.com (img-src — nơi lưu ảnh đại diện, tài liệu).
///
/// ━━ VỀ style-src ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Vẫn cần 'unsafe-inline'. Đợt 6 đã bỏ 296 trong 331 thuộc tính style="" (xem tầng nguyên
/// tử trong zenith.css), nhưng 35 cái còn lại mang GIÁ TRỊ DO DỮ LIỆU QUYẾT ĐỊNH
/// (width:@pct%) — không lớp tĩnh nào thay được, và nonce KHÔNG áp dụng được cho thuộc tính
/// style (chỉ áp dụng cho thẻ). Đây là giới hạn của chính chuẩn CSP, không phải nợ kỹ thuật.
/// Rủi ro cũng thấp hơn hẳn: chèn được CSS không chạy được mã.
///
/// ━━ CÁC LỚP BẢO VỆ KHÁC (giữ nguyên từ bản đầu) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • frame-ancestors 'none' → chống clickjacking
///   • form-action 'self'     → chèn được HTML cũng không gửi form ra máy chủ ngoài
///   • base-uri 'self'        → chặn &lt;base&gt; injection đổi hướng mọi đường dẫn tương đối
///   • object-src 'none'      → chặn plugin nhúng
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// 🆕 (2026-12-17, đợt 55) Phần CSP cố định + gốc cổng thanh toán VNPay trong form-action.
    ///
    /// Nút "Nạp" là một form POST về chính Zenith (có token chống CSRF), máy chủ tạo đơn rồi CHUYỂN HƯỚNG sang VNPay.
    /// Chrome áp form-action cho cả các bước chuyển hướng sau khi gửi form: chỉ có 'self' thì bước chuyển sang
    /// cổng VNPay bị chặn và người dùng đứng im ở trang trắng. Chỉ thêm ĐÚNG gốc https của cổng đang cấu
    /// hình — form vẫn không gửi được tới bất kỳ máy chủ nào khác.
    /// </summary>
    private readonly string _cspTinh;

    public SecurityHeadersMiddleware(RequestDelegate next, Zenith.Application.Features.Tokens.VnPayConfig? vnpay = null)
    {
        _next = next;
        var goc = vnpay?.PaymentOrigin;
        _cspTinh = goc == null ? CspTinh : CspTinh.Replace("form-action 'self'", "form-action 'self' " + goc);
    }

    /// <summary>
    /// Phần CSP KHÔNG phụ thuộc nonce — dựng sẵn một lần để mỗi request chỉ còn nối thêm một
    /// đoạn ngắn thay vì ghép lại cả chuỗi mười mấy chỉ thị.
    /// </summary>
    private static readonly string CspTinh = string.Join("; ", new[]
    {
        "default-src 'self'",

        // Dòng DỰ PHÒNG cho trình duyệt chưa hỗ trợ -elem/-attr. Trình duyệt mới bỏ qua nó
        // cho script vì đã có hai dòng cụ thể hơn ngay dưới.
        "script-src 'self' 'unsafe-inline'",

        // Thuộc tính xử lý sự kiện nội tuyến (44 chỗ) — xem phần "PHẦN CÒN HỞ" ở chú thích lớp.
        // 🔧 (2026-09-20, đợt 17) 'none' — KHÔNG thuộc tính xử lý sự kiện nội tuyến nào được
        // chạy. Nói rõ 'none' thay vì bỏ hẳn dòng: bỏ hẳn thì chỉ thị này rơi về script-src ở
        // trên, mà dòng đó buộc phải giữ 'unsafe-inline' cho trình duyệt cũ — tức là chỗ hở
        // quay lại đúng như cũ mà nhìn vào chính sách thì tưởng đã đóng.
        "script-src-attr 'none'",

        "style-src 'self' 'unsafe-inline'",
        "font-src 'self' data:",
        // Ảnh đại diện + tài liệu nằm trên Cloudinary; data:/blob: cho phần xem trước ảnh trước khi tải lên
        "img-src 'self' data: blob: https://res.cloudinary.com",
        // 'self' đã bao gồm cả WebSocket cùng nguồn (SignalR) theo chuẩn CSP hiện hành
        "connect-src 'self'",
        "frame-ancestors 'none'",
        "base-uri 'self'",
        "form-action 'self'",
        "object-src 'none'"
    });

    public async Task InvokeAsync(HttpContext context)
    {
        // Sinh nonce TRƯỚC khi gọi _next: view được render bên trong lời gọi đó và cần đọc
        // được giá trị này. Đặt sau thì mọi script sẽ mang nonce rỗng và không chạy.
        //
        // 🔧 (2026-10-04, đợt 22) DÙNG LẠI nonce nếu request này đã có — không sinh cái mới.
        //
        // Middleware này chạy HAI LẦN cho mọi trang lỗi: UseStatusCodePagesWithReExecute (đăng ký
        // phía ngoài, xem Program.cs) thấy 404/403/500 thì cho pipeline chạy lại với đường dẫn
        // /Home/Status/{mã}, trên CÙNG một HttpContext. Lần hai, tiêu đề CSP đã có sẵn từ lần một
        // nên bị bỏ qua (phép kiểm ContainsKey bên dưới), nhưng bản cũ vẫn sinh nonce MỚI và ghi
        // đè vào Items. Kết quả: tiêu đề mang nonce A, còn mọi thẻ script trong trang lỗi mang
        // nonce B ⇒ trình duyệt chặn hết script nội tuyến của _Layout.
        //
        // Triệu chứng trên màn hình: ở trang "Không tìm thấy trang này", bấm vào tên người dùng
        // không mở menu, nút 🔍 không mở bảng lệnh, và không có thông báo lỗi nào — chỉ một dòng
        // "Refused to execute inline script" trong console. Đúng lúc người dùng đang lạc đường
        // thì các lối thoát lại chết.
        var nonce = CspNonce.Of(context);
        if (nonce.Length == 0)
        {
            nonce = CspNonce.Generate();
            context.Items[CspNonce.ItemKey] = nonce;
        }

        var headers = context.Response.Headers;

        // Dùng phép gán có kiểm tra: nếu proxy/host đã đặt sẵn thì không ghi đè
        if (!headers.ContainsKey("Content-Security-Policy"))
            headers["Content-Security-Policy"] =
                _cspTinh + $"; script-src-elem 'self' 'nonce-{nonce}'";

        // Chặn trình duyệt "đoán" kiểu file — nguồn gốc của nhiều lỗ XSS qua file tải lên
        headers["X-Content-Type-Options"] = "nosniff";

        // Bản cũ của frame-ancestors, vẫn cần cho trình duyệt đời cũ
        headers["X-Frame-Options"] = "DENY";

        // Không rò đường dẫn đầy đủ (có thể chứa id) sang site khác
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

        // Tắt các quyền không dùng tới. GIỮ microphone=(self) vì tính năng nhập bằng giọng nói
        // trong RAG Chat cần nó — bỏ dòng self này là nút 🎙 chết ngay mà không báo lỗi rõ ràng.
        headers["Permissions-Policy"] = "geolocation=(), camera=(), payment=(), usb=(), microphone=(self)";

        await _next(context);
    }
}
