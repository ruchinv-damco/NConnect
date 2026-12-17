using System.ComponentModel.DataAnnotations;

namespace NConnect.Shared.DTOs;

public class RegisterRequest
{
    [Required, MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(8), MaxLength(100)]
    public string Password { get; set; } = string.Empty;

    [Required, MaxLength(120)]
    public string Location { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string ProfessionalHeadline { get; set; } = string.Empty;

    [Range(0, 60)]
    public decimal TotalExperienceYears { get; set; }

    [Required, MaxLength(500)]
    public string Skills { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? ContactNumber { get; set; }

    public bool ShowContactInPosts { get; set; }

    [Url, MaxLength(500)]
    public string? ResumeUrl { get; set; }

}

public class LoginRequest
{
    [Required, EmailAddress, MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string Password { get; set; } = string.Empty;
}

public class AuthResponse
{
    public string Token { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public bool ApprovalRequired { get; set; }
    public bool ProfileRequired { get; set; }
}

public record SignInConfiguration(bool OtpEnabled, bool LocalPasswordEnabled, string Environment);
public record OtpStartRequest(string Email, string RedirectUri);
public record OtpStartResponse(string AuthorizationUrl, string State);
public record OtpCompleteRequest(string Code, string State);
public record RegistrationPolicyDto(bool RequireAdminApproval, int Revision);
public record RegistrationPolicyUpdate(bool RequireAdminApproval, int Revision, string Reason);
