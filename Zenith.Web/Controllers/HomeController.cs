using Microsoft.AspNetCore.Mvc;

namespace Zenith.Web.Controllers;

public class HomeController : Controller
{
    /// <summary>
    /// 🔧 (2026-10-29, đợt 34) Người ĐÃ đăng nhập vẫn xem được trang chủ.
    ///
    /// Trước đây ai đã đăng nhập mở "/" đều bị đẩy thẳng sang /dashboard — nên sau khi đăng nhập không còn đường
    /// nào quay lại trang chủ (August báo 29/10, đúng lúc trang chủ vừa được làm lại để trình diễn). Lối tắt "vào
    /// thẳng bảng điều khiển" vẫn còn: AuthController.Login chuyển về /dashboard sau khi đăng nhập, logo trên thanh
    /// trên trỏ /dashboard. Trang chủ tự đổi nút kêu gọi theo trạng thái đăng nhập (xem đầu Index.cshtml).
    /// Bỏ luôn ICurrentUserService khỏi hàm dựng: Index là chỗ DUY NHẤT dùng nó; để lại một trường không ai đọc là
    /// cảnh báo khi build. Controller do MVC tự dựng nên bớt tham số không phải sửa đăng ký DI nào.
    /// </summary>
    public IActionResult Index() => View();

    /// <summary>
    /// 🔧 (2026-09-30, đợt 20) Trả về ĐÚNG mã 500, không phải 200.
    ///
    /// Đường chính không còn đi qua đây nữa — GlobalExceptionMiddleware nay đặt mã 500 và để
    /// UseStatusCodePagesWithReExecute dựng /Home/Status/500 ngay tại URL gốc. Giữ action này làm
    /// đường lui (một số công cụ và mẫu ASP.NET trỏ sẵn tới /Home/Error), nhưng nó PHẢI nói thật
    /// về mã trạng thái: trả 200 cho một trang lỗi là đúng kiểu hỏng im lặng mà chú thích của
    /// Status ngay bên dưới đã cảnh báo — và cũng là lý do trang lỗi từng hiện to con số "200".
    /// </summary>
    public IActionResult Error()
    {
        Response.StatusCode = 500;
        return View();
    }

    public IActionResult Privacy() => View();

    /// <summary>
    /// 🆕 (2026-09-13, đợt 11) Trang cho các mã lỗi HTTP (404, 403, 500…).
    ///
    /// Nhận mã qua đường dẫn từ UseStatusCodePagesWithReExecute. Trả về ĐÚNG mã đó chứ không
    /// phải 200: nếu trả 200 thì trình duyệt, công cụ tìm kiếm và cả log của chính dự án đều
    /// tưởng mọi thứ bình thường — đúng kiểu lỗi im lặng mà dự án này luôn tránh.
    /// </summary>
    // range(100,599): mã ngoài khoảng đó làm Response.StatusCode ném ArgumentOutOfRangeException —
    // tức là trang lỗi lại tự gây ra một lỗi khác, kiểu hỏng khó chịu nhất khi đang chẩn đoán.
    [Route("Home/Status/{code:int:range(100,599)}")]
    public IActionResult Status()
    {
        // 🔧 (2026-12-24, đợt 63) Đọc mã từ RouteData, KHÔNG nhận qua tham số action. Trang lỗi được dựng lại ngay trên yêu cầu bị
        // hỏng; khi yêu cầu đó là một tệp quá lớn thì bước gắn tham số cũng phải đọc biểu mẫu, đọc hỏng, và mọi tham số thành giá trị
        // mặc định ⇒ code = 0: mã HTTP không hợp lệ và trang ghi "Lỗi 0". RouteData không đụng tới thân yêu cầu.
        var code = int.TryParse(RouteData.Values["code"]?.ToString(), out var ma) ? ma : 500;

        // Tệp vượt giới hạn: bộ lọc chống giả mạo là nơi đầu tiên đọc biểu mẫu nên nó báo 400 ("thiếu mã"), che mất lý do thật.
        if (HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>()?.MaxRequestBodySize is long toiDa
            && Request.ContentLength > toiDa)
            code = StatusCodes.Status413PayloadTooLarge;

        Response.StatusCode = code;
        return View(code);
    }
}
