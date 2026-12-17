using Microsoft.Extensions.Configuration;
namespace NConnect.Api.Security;

public class EnvironmentPolicy(IConfiguration config)
{
    public bool Hosted => !string.IsNullOrWhiteSpace(config["WEBSITE_SITE_NAME"]) || config["AZURE_FUNCTIONS_ENVIRONMENT"] == "Production";
    public string Name => config["App:Environment"] ?? (Hosted ? "Production" : "Development");
    public bool Production => Name.Equals("Production", StringComparison.OrdinalIgnoreCase);
    public bool LocalPasswordEnabled(Uri url) => false;
    public bool Matches(string stamp) => Production ? stamp == "Production" : stamp == "NonProduction";
    public bool MatchesInstance(Guid id) => (!Hosted && !Production) ||
        (Guid.TryParse(config["App:DatabaseId"], out var expected) && expected != Guid.Empty && expected == id);
    public void Validate()
    {
        if (!new[] { "Production", "Development", "Test", "Staging" }.Contains(Name)) throw new InvalidOperationException("Invalid App__Environment.");
        if (Hosted && config["App:Environment"] is null) throw new InvalidOperationException("Set App__Environment explicitly for hosted environments.");
    }
}
