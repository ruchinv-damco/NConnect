using NConnect.Shared.Enums;

namespace NConnect.Api.Data.Entities;

public class User
{
    public Guid UserId { get; set; } = Guid.NewGuid();
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? ContactNumber { get; set; }
    public bool ShowContactInPosts { get; set; }
    public string Location { get; set; } = string.Empty;
    public string ProfessionalHeadline { get; set; } = string.Empty;
    public decimal TotalExperienceYears { get; set; }
    public string Skills { get; set; } = string.Empty;
    public string? ResumeUrl { get; set; }
    public AccountStatus AccountStatus { get; set; } = AccountStatus.Active;
    public bool IsAdmin { get; set; }
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

    public ICollection<JobOpening> JobOpenings { get; set; } = new List<JobOpening>();
    public ICollection<JobSeekerPost> JobSeekerPosts { get; set; } = new List<JobSeekerPost>();
}
