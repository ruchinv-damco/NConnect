namespace NConnect.Api.Data.Entities;
public class JobApplication
{
    public Guid JobId { get; set; }
    public Guid UserId { get; set; }
    public bool Active { get; set; }
    public Guid? ResumeId { get; set; }
    public string RecruiterNote { get; set; } = "";
    public DateTime AppliedAt { get; set; }
}
public class UserJobState
{
    public Guid UserId { get; set; }
    public Guid JobId { get; set; }
    public string Note { get; set; } = "";
    public string Color { get; set; } = "default";
}
public class StoredMedia
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Kind { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public string? B2FileId { get; set; }
    public string? B2FileName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
public class StorageBudget
{
    public int Id { get; set; }
    public long UploadedBytes { get; set; }
    public long DownloadedBytes { get; set; }
    public string Month { get; set; } = "";
    public int UploadsToday { get; set; }
    public string Day { get; set; } = "";
}
