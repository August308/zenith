namespace Zenith.Application.Common;

/// <summary>
/// Wrapper kết quả từ Application layer — chuẩn hóa Success/Failure/NotFound/ValidationError.
/// ♻️ EduRAG: Copy nguyên từ EduRAG.Models.Result[T] — pattern rất tốt, giữ 100%.
/// Dùng xuyên suốt toàn bộ Service và Handler trong Zenith.
/// </summary>
public class Result<T>
{
    public bool IsSuccess { get; private set; }
    public T? Data { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public int StatusCode { get; private set; }
    public List<string> Errors { get; private set; } = new();

    public static Result<T> Success(T data, string message = "Thành công") =>
        new() { IsSuccess = true, Data = data, Message = message, StatusCode = 200 };

    public static Result<T> Failure(string message, int statusCode = 500) =>
        new() { IsSuccess = false, Message = message, StatusCode = statusCode };

    public static Result<T> NotFound(string message = "Không tìm thấy") =>
        new() { IsSuccess = false, Message = message, StatusCode = 404 };

    public static Result<T> ValidationError(List<string> errors) =>
        new() { IsSuccess = false, Message = "Dữ liệu không hợp lệ", Errors = errors, StatusCode = 400 };

    public static Result<T> Unauthorized(string message = "Không có quyền truy cập") =>
        new() { IsSuccess = false, Message = message, StatusCode = 401 };
}
