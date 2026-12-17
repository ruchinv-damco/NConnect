using System.ComponentModel.DataAnnotations;
using NConnect.Shared.Enums;

namespace NConnect.Shared.DTOs;

public class UserProfileDto
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? ContactNumber { get; set; }
    public bool ShowContactInPosts { get; set; }
    public string Location { get; set; } = string.Empty;
    public string ProfessionalHeadline { get; set; } = string.Empty;
    public decimal TotalExperienceYears { get; set; }
    public string Skills { get; set; } = string.Empty;
    public string? ResumeUrl { get; set; }
    public Guid? ResumeId { get; set; }
    public Guid? PhotoId { get; set; }
    public bool UploadsEnabled { get; set; }
    public AvailabilityStatus AvailabilityStatus { get; set; }
    public DateTime CreatedDate { get; set; }
}

public class UpdateProfileRequest
{
    public AvailabilityStatus AvailabilityStatus { get; set; } = AvailabilityStatus.ActivelyLooking;
    [Required, MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? ContactNumber { get; set; }

    public bool ShowContactInPosts { get; set; }

    [Required, MaxLength(120)]
    public string Location { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string ProfessionalHeadline { get; set; } = string.Empty;

    [Range(0, 60)]
    public decimal TotalExperienceYears { get; set; }

    [Required, MaxLength(500)]
    public string Skills { get; set; } = string.Empty;

    [Url, MaxLength(500)]
    public string? ResumeUrl { get; set; }
}
