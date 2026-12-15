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

    [Required]
    public string InviteCode { get; set; } = string.Empty;
}

public class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public class AuthResponse
{
    public string Token { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
}
