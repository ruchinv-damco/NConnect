using NConnect.Shared.Enums;

namespace NConnect.Api.Data.Entities;

public class JobOpening
{
    public Guid JobId { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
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
    public VacancyStatus Status { get; set; } = VacancyStatus.Open;
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedDate { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
}
