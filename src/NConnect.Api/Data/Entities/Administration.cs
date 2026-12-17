namespace NConnect.Api.Data.Entities;

public class AdminAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ActorId { get; set; }
    public Guid UserId { get; set; }
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Before { get; set; } = "";
    public string After { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuthAttemptWindow
{
    public string Key { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public int Count { get; set; }
}
