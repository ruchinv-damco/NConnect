using System.ComponentModel.DataAnnotations;
using NConnect.Shared.Enums;

namespace NConnect.Shared.DTOs;

public class CreateReportRequest
{
    public PostType TargetType { get; set; }
    public Guid TargetId { get; set; }
    [Required, MaxLength(500)] public string Reason { get; set; } = string.Empty;
}

public class ReportDto
{
    public Guid ReportId { get; set; }
    public Guid ReporterUserId { get; set; }
    public string ReporterName { get; set; } = string.Empty;
    public PostType TargetType { get; set; }
    public Guid TargetId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int Status { get; set; }
    public DateTime CreatedDate { get; set; }
}

public class UpdateAccountStatusRequest
{
    public AccountStatus Status { get; set; }
}
