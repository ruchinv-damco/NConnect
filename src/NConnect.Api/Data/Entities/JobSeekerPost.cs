using NConnect.Shared.Enums;

namespace NConnect.Api.Data.Entities;

public class JobSeekerPost
{
    public Guid PostId { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string ProfessionalHeadline { get; set; } = string.Empty;
    public decimal ExperienceYears { get; set; }
    public string Skills { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public WorkArrangement PreferredWorkArrangement { get; set; }
    public EmploymentType? PreferredEmploymentType { get; set; }
    public string? ResumeUrl { get; set; }
    public AvailabilityStatus AvailabilityStatus { get; set; } = AvailabilityStatus.ActivelyLooking;
    public string? Introduction { get; set; }
    public string? ContactPreferences { get; set; }
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedDate { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
}
