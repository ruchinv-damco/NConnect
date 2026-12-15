using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NConnect.Api.Data;
using NConnect.Api.Security;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices((context, services) =>
    {
        var connStr = context.Configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=NConnectDb;Trusted_Connection=True;";

        services.AddDbContext<NConnectDbContext>(options =>
            options.UseSqlServer(connStr, sql =>
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null)));

        services.AddSingleton<JwtTokenService>();
    })
    .Build();

await host.RunAsync();
