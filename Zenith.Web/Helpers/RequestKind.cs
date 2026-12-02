using Microsoft.AspNetCore.Http;

namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-11-16, đợt 41) Các câu hỏi "request này là gì" mà trước đây năm nơi tự viết lại bằng tay.
///
/// zenithFetch (zenith.js) luôn gửi tiêu đề <c>X-Requested-With: fetch</c>; điều hướng trang thật của trình duyệt luôn
/// gửi <c>Accept: text/html</c>. Hai dấu hiệu đó sinh ra các quy tắc KHÁC NHAU, và mỗi nơi cần đúng quy tắc của nó:
///   • <see cref="IsBackgroundFetch"/> — chỉ xét tiêu đề. Dùng ở khung trang (bỏ phần chỉ _Layout cần) và ở hộp thư hỗ
///     trợ (trả JSON cho JavaScript, chuyển hướng cho form thường).
///   • <see cref="PrefersNonHtml"/> — tiêu đề HOẶC không xin HTML. Dùng khi phải chọn giữa "trả mã lỗi + JSON" và "chuyển
///     sang trang khác": thiếu vế Accept thì công cụ bên ngoài (curl, kiểm thử) nhận về một trang HTML đăng nhập với
///     mã 200 — qua được <c>if (!response.ok)</c> rồi vỡ ở bước đọc JSON.
///   • <see cref="WantsJsonError"/> — tiêu đề HOẶC xin rõ <c>application/json</c>. Dùng ở hai nơi dựng PHẢN HỒI LỖI:
///     GlobalExceptionMiddleware (500) và nhánh UseStatusCodePages trong Program.cs (404/403…).
///
/// 🔧 (2026-11-25, đợt 45) Thêm <see cref="WantsJsonError"/>. Trước đây hai nơi dựng phản hồi lỗi mỗi nơi tự viết lại quy
/// tắc này và đã lệch nhau: middleware so tiêu đề KHÔNG phân biệt hoa thường, Program.cs thì CÓ. Gom về một hàm để
/// không lệch thêm. Cố ý KHÔNG dùng <see cref="PrefersNonHtml"/> ở hai nơi đó: request không gửi Accept (curl, thẻ img,
/// trình kiểm thử) sẽ mất trang lỗi HTML đang thấy — đổi hành vi mà người dùng nhìn thấy không phải việc của đợt này.
/// </summary>
public static class RequestKind
{
    /// <summary>
    /// Lời gọi đi qua zenithFetch. So KHÔNG phân biệt hoa thường: tên tiêu đề vốn không phân biệt, và một nơi gọi tự đặt
    /// "Fetch" không được rơi sang nhánh trả HTML (đợt 45 — trước đây so phân biệt hoa thường).
    /// </summary>
    public static bool IsBackgroundFetch(this HttpRequest request)
        => string.Equals(request.Headers["X-Requested-With"].ToString(), "fetch", StringComparison.OrdinalIgnoreCase);

    public static bool PrefersNonHtml(this HttpRequest request)
        => request.IsBackgroundFetch() || !request.Headers.Accept.ToString().Contains("text/html");

    /// <summary>
    /// Phản hồi LỖI cho request này nên là JSON (thay cho trang lỗi HTML)? Đúng khi đi qua zenithFetch, hoặc nơi gọi tự
    /// xin <c>application/json</c> (thien-dinh.js, công cụ bên ngoài).
    /// </summary>
    public static bool WantsJsonError(this HttpRequest request)
        => request.IsBackgroundFetch()
           || request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
}
