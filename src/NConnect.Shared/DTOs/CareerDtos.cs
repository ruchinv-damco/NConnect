using System.ComponentModel.DataAnnotations;
namespace NConnect.Shared.DTOs;
public class CareerJobDto : JobOpeningDto
{
    public bool Applied { get; set; }
    public string Note { get; set; } = "";
    public string Color { get; set; } = "default";
}
public class ApplicantDto
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Headline { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public Guid? PhotoId { get; set; }
    public Guid? ResumeId { get; set; }
    public string Note { get; set; } = "";
}
public class JobStateRequest
{
    [MaxLength(2000)] public string Note { get; set; } = "";
    public string Color { get; set; } = "default";
}
public class ApplicantNoteRequest
{
    [MaxLength(2000)] public string Note { get; set; } = "";
}
public record JobStatusRequest(bool Open);
public record MediaResult(Guid Id);
