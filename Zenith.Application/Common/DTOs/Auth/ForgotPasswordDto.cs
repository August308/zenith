namespace Zenith.Application.Common.DTOs.Auth;
/// <summary>♻️ EduRAG: ForgotPassword flow giữ nguyên pattern PasswordResetToken.</summary>
public class ForgotPasswordDto { public string Email { get; set; } = string.Empty; }
public class ResetPasswordDto
{
    public string Token { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}