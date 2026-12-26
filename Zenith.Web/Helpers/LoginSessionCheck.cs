using System.Security.Claims;
using Zenith.Application.Common;
using Zenith.Domain.Entities;

namespace Zenith.Web.Helpers;

/// <summary>🆕 (2026-12-24, đợt 63) Đối chiếu JWT của yêu cầu với dòng Users — luật nằm ở <see cref="LoginSession"/>.</summary>
public static class LoginSessionCheck
{
    public static bool PhienConHieuLuc(this HttpContext http, User nguoi, ClaimsPrincipal? nguoiGoi = null)
    {
        var the = nguoiGoi ?? http.User;
        return LoginSession.IsAlive(the.FindFirst(LoginSession.SessionClaim)?.Value, the.FindFirst(LoginSession.PasswordClaim)?.Value,
            nguoi.RefreshToken, nguoi.PasswordHash, http.RequestServices.GetRequiredService<ClosedSessions>());
    }
}
