using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using NConnect.Client;
using NConnect.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBaseAddress = builder.HostEnvironment.BaseAddress;
if (builder.HostEnvironment.IsDevelopment() && new Uri(apiBaseAddress).IsLoopback)
    apiBaseAddress = builder.Configuration["ApiBaseAddress"] ?? apiBaseAddress;

builder.Services.AddScoped(sp => new HttpClient
{
    BaseAddress = new Uri(apiBaseAddress)
});
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<MediaClient>();

var host = builder.Build();
await host.Services.GetRequiredService<AuthService>().InitializeAsync();
await host.RunAsync();
