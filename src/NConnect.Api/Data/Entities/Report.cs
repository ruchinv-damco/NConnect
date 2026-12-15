using NConnect.Shared.Enums;

namespace NConnect.Api.Data.Entities;

public class Report
{
    public Guid ReportId { get; set; } = Guid.NewGuid();
    public Guid ReporterUserId { get; set; }
    public PostType TargetType { get; set; }
    public Guid TargetId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int Status { get; set; } = 1; // 1=Pending, 2=Reviewed, 3=Dismissed
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

    public User ReporterUser { get; set; } = null!;
}
