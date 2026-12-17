using System.ComponentModel.DataAnnotations;
using NConnect.Shared.Enums;
namespace NConnect.Shared.DTOs;

public class AdminUserDto
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? ContactNumber { get; set; }
    public string Location { get; set; } = "";
    public string ProfessionalHeadline { get; set; } = "";
    public string Skills { get; set; } = "";
    public decimal TotalExperienceYears { get; set; }
    public AccountStatus AccountStatus { get; set; }
    public string RegistrationSource { get; set; } = "";
    public bool IsAdmin { get; set; }
    public DateTime CreatedDate { get; set; }
    public int Revision { get; set; }
}

public class AdminUserUpdate
{
    [Required, MaxLength(120)] public string FullName { get; set; } = "";
    [MaxLength(30)] public string? ContactNumber { get; set; }
    [MaxLength(120)] public string Location { get; set; } = "";
    [MaxLength(200)] public string ProfessionalHeadline { get; set; } = "";
    [MaxLength(500)] public string Skills { get; set; } = "";
    [Range(0,60)] public decimal TotalExperienceYears { get; set; }
    public AccountStatus AccountStatus { get; set; }
    public int Revision { get; set; }
    [Required, MaxLength(500)] public string Reason { get; set; } = "";
}

public class AdminAuditDto
{
    public Guid Id { get; set; }
    public string ActorName { get; set; } = "";
    public string UserName { get; set; } = "";
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Before { get; set; } = "";
    public string After { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
