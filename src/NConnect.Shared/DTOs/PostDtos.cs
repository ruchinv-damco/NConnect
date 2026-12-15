using System.ComponentModel.DataAnnotations;
using NConnect.Shared.Enums;

namespace NConnect.Shared.DTOs;

public class JobOpeningDto
{
    public Guid JobId { get; set; }
    public Guid UserId { get; set; }
    public string PostedByName { get; set; } = string.Empty;
    public string? ContactEmail { get; set; }
    public string? ContactNumber { get; set; }
    public string JobTitle { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string RequiredSkills { get; set; } = string.Empty;
    public string ExperienceRequired { get; set; } = string.Empty;
    public string? SalaryRange { get; set; }
    public string Location { get; set; } = string.Empty;
    public WorkArrangement WorkArrangement { get; set; }
    public EmploymentType EmploymentType { get; set; }
    public string ApplicationInstructions { get; set; } = string.Empty;
    public VacancyStatus Status { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime UpdatedDate { get; set; }
}

public class CreateJobOpeningRequest
{
    [Required, MaxLength(150)] public string JobTitle { get; set; } = string.Empty;
    [Required, MaxLength(150)] public string CompanyName { get; set; } = string.Empty;
    [Required] public string Description { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string RequiredSkills { get; set; } = string.Empty;
    [Required, MaxLength(50)] public string ExperienceRequired { get; set; } = string.Empty;
    [MaxLength(100)] public string? SalaryRange { get; set; }
    [Required, MaxLength(120)] public string Location { get; set; } = string.Empty;
    public WorkArrangement WorkArrangement { get; set; }
    public EmploymentType EmploymentType { get; set; }
    [Required, MaxLength(1000)] public string ApplicationInstructions { get; set; } = string.Empty;
}

public class UpdateJobOpeningRequest : CreateJobOpeningRequest
{
    public VacancyStatus Status { get; set; } = VacancyStatus.Open;
}

public class JobSeekerPostDto
{
    public Guid PostId { get; set; }
    public Guid UserId { get; set; }
    public string PostedByName { get; set; } = string.Empty;
    public string? ContactEmail { get; set; }
    public string? ContactNumber { get; set; }
    public string ProfessionalHeadline { get; set; } = string.Empty;
    public decimal ExperienceYears { get; set; }
    public string Skills { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public WorkArrangement PreferredWorkArrangement { get; set; }
    public EmploymentType? PreferredEmploymentType { get; set; }
    public string? ResumeUrl { get; set; }
    public AvailabilityStatus AvailabilityStatus { get; set; }
    public string? Introduction { get; set; }
    public string? ContactPreferences { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime UpdatedDate { get; set; }
}

public class CreateJobSeekerPostRequest
{
    [Required, MaxLength(200)] public string ProfessionalHeadline { get; set; } = string.Empty;
    [Range(0, 60)] public decimal ExperienceYears { get; set; }
    [Required, MaxLength(500)] public string Skills { get; set; } = string.Empty;
    [Required, MaxLength(120)] public string Location { get; set; } = string.Empty;
    public WorkArrangement PreferredWorkArrangement { get; set; }
    public EmploymentType? PreferredEmploymentType { get; set; }
    [Url, MaxLength(500)] public string? ResumeUrl { get; set; }
    public AvailabilityStatus AvailabilityStatus { get; set; } = AvailabilityStatus.ActivelyLooking;
    [MaxLength(2000)] public string? Introduction { get; set; }
    [MaxLength(300)] public string? ContactPreferences { get; set; }
}

public class UpdateJobSeekerPostRequest : CreateJobSeekerPostRequest { }

public class FeedItemDto
{
    public Guid Id { get; set; }
    public PostType PostType { get; set; }
    public Guid UserId { get; set; }
    public string PostedByName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string Location { get; set; } = string.Empty;
    public WorkArrangement WorkArrangement { get; set; }
    public string Skills { get; set; } = string.Empty;
    public string StatusLabel { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? ResumeUrl { get; set; }
    public DateTime CreatedDate { get; set; }
}
