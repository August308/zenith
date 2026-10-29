namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Service lấy thông tin user hiện tại từ JWT token trong HttpContext.
/// 🆕 Zenith: Thay Session.GetInt32("UserId") của EduRAG.
/// Inject IHttpContextAccessor, extract claim từ JWT.
/// </summary>
public interface ICurrentUserService
{
    /// <summary>UserId từ JWT claim — null nếu chưa authenticate.</summary>
    Guid? UserId { get; }

    /// <summary>Email từ JWT claim.</summary>
    string? Email { get; }

    /// <summary>FullName từ JWT claim.</summary>
    string? FullName { get; }

    /// <summary>User đã authenticate chưa.</summary>
    bool IsAuthenticated { get; }
}
