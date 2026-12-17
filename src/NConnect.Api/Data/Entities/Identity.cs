namespace NConnect.Api.Data.Entities;

public class ExternalLoginAttempt
{
    public string StateHash { get; set; } = "";
    public string NonceHash { get; set; } = "";
    public string RedirectUri { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public bool Used { get; set; }
}

public class EnvironmentStamp
{
    public int Id { get; set; }
    public string Name { get; set; } = "NonProduction";
    public Guid InstanceId { get; set; }
}

public class RegistrationPolicy
{
    public int Id { get; set; }
    public bool RequireAdminApproval { get; set; }
    public int Revision { get; set; }
}
