namespace Zenith.Application.Common.DTOs.Auth;
public class AuthResultDto
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public int XpPoints { get; set; }
    public int Level { get; set; }
    public string AccessToken { get; set; } = string.Empty;   // Set vào HttpOnly cookie
    public string RefreshToken { get; set; } = string.Empty;  // Set vào HttpOnly cookie
}