using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NConnect.Api.Data;

// EF tooling runs without the Functions host, so load its local connection setting explicitly.
public class NConnectDbContextFactory : IDesignTimeDbContextFactory<NConnectDbContext>
{
    public NConnectDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (string.IsNullOrWhiteSpace(connection) && File.Exists("local.settings.json"))
        {
            using var settings = JsonDocument.Parse(File.ReadAllText("local.settings.json"));
            if (settings.RootElement.TryGetProperty("Values", out var values) &&
                values.TryGetProperty("ConnectionStrings__DefaultConnection", out var value))
                connection = value.GetString();
        }

        connection ??= "Server=(localdb)\\mssqllocaldb;Database=NConnectDb;Trusted_Connection=True;";
        return new NConnectDbContext(new DbContextOptionsBuilder<NConnectDbContext>()
            .UseSqlServer(connection).Options);
    }
}
