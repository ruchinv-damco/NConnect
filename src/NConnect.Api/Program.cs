using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NConnect.Api.Data;
using NConnect.Api.Security;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults(worker => worker.UseMiddleware<EnvironmentIsolationMiddleware>())
    .ConfigureServices((context, services) =>
    {
        var policy = new EnvironmentPolicy(context.Configuration);
        services.AddSingleton(policy);
        services.AddSingleton<EntraProvider>();
        services.AddHttpClient("entra", client => client.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<OtpAccounts>();
        if ((policy.Hosted || policy.Production) && string.IsNullOrWhiteSpace(context.Configuration.GetConnectionString("DefaultConnection")))
            throw new InvalidOperationException("Configure the environment database.");
        var connStr = context.Configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=NConnectDb;Trusted_Connection=True;";

        if (!policy.Hosted && !policy.Production && policy.Name == "Development" &&
            !new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connStr).DataSource.StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Development requires LocalDB.");

        services.AddDbContext<NConnectDbContext>(options =>
            options.UseSqlServer(connStr, sql =>
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null)));

        services.AddScoped<JwtTokenService>();
        services.AddScoped<AuthThrottle>();
        services.AddHttpClient<NConnect.Api.Storage.B2Storage>(client => client.Timeout = TimeSpan.FromSeconds(20)).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    })
    .Build();

await host.RunAsync();
