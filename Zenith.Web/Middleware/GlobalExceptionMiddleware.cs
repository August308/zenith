using System.Text.Json;
using Zenith.Web.Helpers;   // 🆕 (đợt 45) RequestKind.WantsJsonError

namespace Zenith.Web.Middleware;

/// <summary>
/// Bắt mọi ngoại lệ chưa được xử lý, trả JSON cho lời gọi nền và chuyển trang lỗi cho trình duyệt.
///
/// 🔧 (2026-09-28, đợt 18) VIẾT LẠI phần quyết định. Bản cũ có hai lỗi độc lập, cả hai đều làm
/// thông báo lỗi sai lệch đúng lúc người dùng cần biết chuyện gì đang xảy ra.
/// </summary>
public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception");

            // ── ① PHẢN HỒI ĐÃ BẮT ĐẦU GỬI thì không còn gì sửa được ──────────────────────
            //
            // Đặt StatusCode, ContentType hay gọi Redirect sau khi tiêu đề đã đi rồi đều ném
            // InvalidOperationException — và ngoại lệ mới đó THAY THẾ ngoại lệ gốc, nên nhật ký
            // ghi sai nguyên nhân và người sửa đi tìm nhầm chỗ.
            //
            // Đây không phải tình huống lý thuyết: /chat/stream là SSE, phản hồi bắt đầu ngay ở
            // token đầu tiên. Mô hình lỗi giữa dòng thì đúng nhánh này. Triệu chứng nhìn thấy:
            // câu trả lời dừng giữa câu, không thông báo gì.
            //
            // Ném lại để tầng máy chủ đóng kết nối — cách duy nhất còn đúng ở thời điểm này.
            if (context.Response.HasStarted)
            {
                _logger.LogWarning("Phản hồi đã bắt đầu gửi, không ghi được trang lỗi (đường dẫn {Path})",
                    context.Request.Path);
                throw;
            }

            // ── ② NHẬN RA LỜI GỌI NỀN bằng CÙNG dấu hiệu mà Program.cs dùng ─────────────
            //
            // Bản cũ chỉ xét tiêu đề Accept. Nhưng zenithFetch — một cửa duy nhất mà mọi lời gọi
            // nền đi qua — KHÔNG gửi Accept, nó gửi `X-Requested-With: fetch`. Hậu quả: lỗi 500
            // ở /flashcard/rate, /chat/send hay /alert/read rơi vào nhánh chuyển trang ⇒ trả 302
            // ⇒ fetch tự đi theo ⇒ nhận về HTML kèm mã 200 ⇒ res.ok là true ⇒ res.json() ném ⇒
            // người học thấy "Lỗi kết nối. Thử lại sau" và bấm lại bao nhiêu lần cũng vô ích.
            //
            // Đúng y lớp lỗi mà chú thích đợt 7 trong zenithFetch nói đã diệt — nhưng chỉ diệt
            // cho mã 401, còn 500 thì vẫn còn nguyên tới giờ.
            //
            // Xét CẢ HAI dấu hiệu: X-Requested-With cho mọi thứ đi qua zenithFetch, Accept cho
            // những nơi gọi tự đặt tiêu đề (thien-dinh.js) và cho công cụ bên ngoài.
            //
            // 🔧 (2026-11-25, đợt 45) Quy tắc này nay ở RequestKind.WantsJsonError — dùng chung với nhánh
            // UseStatusCodePages trong Program.cs. Hai bản chép tay trước đây đã lệch nhau (bản này so tiêu đề không
            // phân biệt hoa thường, bản kia có).
            var laGoiNen = context.Request.WantsJsonError();

            if (laGoiNen)
            {
                // 🔧 Dọn tiêu đề nửa vời mà nhánh hỏng có thể đã đặt (Content-Type, Content-Length…),
                // để phản hồi JSON dưới đây không bị lẫn tiêu đề của một kiểu nội dung khác.
                //
                // Headers.Clear() chứ KHÔNG phải Response.Clear(): ASP.NET Core không có
                // Response.Clear() — đó là API của System.Web thời ASP.NET cổ điển. Viết sai thì
                // CẢ SOLUTION không biên dịch được (CS1061), và trong môi trường không chạy được
                // `dotnet build` thì lỗi đó chỉ lộ ra trên máy người dùng.
                //
                // An toàn ở đây vì nhánh HasStarted phía trên đã bảo đảm chưa gửi gì đi.
                context.Response.Headers.Clear();
                context.Response.StatusCode = 500;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(
                    JsonSerializer.Serialize(new { success = false, message = "Lỗi hệ thống, thử lại sau" }));
            }
            else
            {
                // ── ③ TRANG LỖI: đặt MÃ 500, KHÔNG chuyển hướng ────────────────────────────
                //
                // 🔧 (2026-09-30, đợt 20) Bản cũ gọi Redirect("/Home/Error"), và cách đó sai ở ba
                // chỗ cùng lúc — nhìn thấy được trong nhật ký thật của August:
                //
                //     HTTP GET /wordshooter responded 302 in 9831 ms
                //     HTTP GET /Home/Error  responded 200 in 126 ms
                //
                //   ① Trình duyệt nhận 302 rồi 200 cho một request đã NỔ. Không công cụ nào — kể cả
                //      nhật ký của chính dự án — biết được là đã có lỗi 500. Đúng kiểu hỏng im lặng
                //      mà chú thích của HomeController.Status đã cảnh báo bằng chính câu đó.
                //   ② Trang lỗi hiện con số lấy từ Context.Response.StatusCode, và sau chuyển hướng
                //      con số đó là 200 ⇒ màn hình ghi to "200" ngay dưới chữ "Lỗi hệ thống".
                //   ③ Địa chỉ trên thanh URL thành /Home/Error, nên MẤT thông tin trang nào vừa hỏng
                //      — thứ cần nhất khi đang chẩn đoán.
                //
                // Đặt mã 500 và KHÔNG ghi thân phản hồi thì UseStatusCodePagesWithReExecute (đăng ký
                // ở Program.cs TRƯỚC middleware này, tức là lớp NGOÀI) sẽ dựng /Home/Status/500 ngay
                // tại URL gốc. Giữ đúng mã, giữ đúng địa chỉ, và dùng lại đúng trang lỗi mà 404/403
                // đang dùng — thay vì hai trang lỗi song song nói hai kiểu.
                //
                // ⚠️ Điều kiện để đường này chạy: KHÔNG được ghi gì vào thân phản hồi ở đây.
                // StatusCodePages bỏ qua khi phản hồi đã có nội dung, và lúc đó người dùng nhận một
                // trang trắng mã 500.
                context.Response.StatusCode = 500;
            }
        }
    }
}
