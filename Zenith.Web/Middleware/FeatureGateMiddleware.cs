using Zenith.Application.Common;
using Zenith.Web.Helpers;

namespace Zenith.Web.Middleware;

/// <summary>
/// 🆕 (2026-12-13, đợt 54) Trả 404 cho mọi endpoint mang <see cref="GamificationFeatureAttribute"/> khi
/// nhóm game/động lực đang tắt.
///
/// PHẢI đứng sau UseRouting (mới biết endpoint nào được chọn) và TRƯỚC UseAuthentication/UseAuthorization
/// (để người chưa đăng nhập cũng nhận 404 chứ không bị chuyển sang trang đăng nhập). 404 để trống thân:
/// UseStatusCodePagesWithReExecute ở trên sẽ dựng trang "Không tìm thấy" quen thuộc cho trình duyệt, còn
/// lời gọi fetch/JSON thì nhận 404 rỗng như mọi đường dẫn không tồn tại khác.
/// </summary>
public sealed class FeatureGateMiddleware
{
    private readonly RequestDelegate _next;
    private readonly FeatureFlags _flags;

    public FeatureGateMiddleware(RequestDelegate next, FeatureFlags flags)
    {
        _next = next;
        _flags = flags;
    }

    public Task InvokeAsync(HttpContext context)
    {
        if (!_flags.Gamification
            && context.GetEndpoint()?.Metadata.GetMetadata<GamificationFeatureAttribute>() is not null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }
        return _next(context);
    }
}
