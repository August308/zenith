using Microsoft.AspNetCore.Http;

namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-11-16, đợt 41) Hai câu hỏi "request này là gì" mà trước đây năm nơi tự viết lại bằng tay.
///
/// zenithFetch (zenith.js) luôn gửi tiêu đề <c>X-Requested-With: fetch</c>; điều hướng trang thật của trình duyệt luôn
/// gửi <c>Accept: text/html</c>. Hai dấu hiệu đó sinh ra hai quy tắc KHÁC NHAU, và mỗi nơi cần đúng quy tắc của nó:
///   • <see cref="IsBackgroundFetch"/> — chỉ xét tiêu đề. Dùng ở khung trang (bỏ phần chỉ _Layout cần) và ở hộp thư hỗ
///     trợ (trả JSON cho JavaScript, chuyển hướng cho form thường).
///   • <see cref="PrefersNonHtml"/> — tiêu đề HOẶC không xin HTML. Dùng khi phải chọn giữa "trả mã lỗi + JSON" và "chuyển
///     sang trang khác": thiếu vế Accept thì công cụ bên ngoài (curl, kiểm thử) nhận về một trang HTML đăng nhập với
///     mã 200 — qua được <c>if (!response.ok)</c> rồi vỡ ở bước đọc JSON.
/// GlobalExceptionMiddleware và nhánh UseStatusCodePages trong Program.cs có quy tắc riêng (xét Accept: application/json)
/// và GIỮ NGUYÊN — đổi chúng là đổi trang lỗi người dùng nhìn thấy.
/// </summary>
public static class RequestKind
{
    public static bool IsBackgroundFetch(this HttpRequest request)
        => request.Headers["X-Requested-With"] == "fetch";

    public static bool PrefersNonHtml(this HttpRequest request)
        => request.IsBackgroundFetch() || !request.Headers.Accept.ToString().Contains("text/html");
}
