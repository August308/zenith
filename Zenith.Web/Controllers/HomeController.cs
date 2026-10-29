using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Web.Controllers;

public class HomeController : Controller
{
    private readonly ICurrentUserService _currentUser;
    public HomeController(ICurrentUserService currentUser) { _currentUser = currentUser; }

    public IActionResult Index()
    {
        if (_currentUser.IsAuthenticated)
            return RedirectToAction("Index", "Dashboard");
        return View();
    }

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
    public IActionResult Status(int code)
    {
        Response.StatusCode = code;
        return View(code);
    }
}
