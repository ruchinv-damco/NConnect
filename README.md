# NConnect local development

Run the Blazor frontend and Azure Functions API as separate processes. Running only the frontend makes registration POST requests return HTTP 405.

## Prerequisites

- .NET 10 SDK for the frontend, and .NET 8 SDK/runtime for the API.
- [Azure Functions Core Tools v4](https://learn.microsoft.com/azure/azure-functions/functions-run-local).
- SQL Server Express LocalDB, or another local SQL Server instance.
- [Azurite](https://learn.microsoft.com/azure/storage/common/storage-use-azurite), available through VS Code or npm (`npm install --global azurite`).
- EF Core 8 CLI tooling. If missing: `dotnet tool install --global dotnet-ef --version 8.0.*`.

## One-time configuration and database setup

From the repository root in PowerShell:

```powershell
dotnet restore NConnect.sln
Set-Location src/NConnect.Api
if (!(Test-Path local.settings.json)) {
    Copy-Item local.settings.example.json local.settings.json
}
dotnet ef database update
```

The example uses Windows LocalDB and database `NConnectDb`. For another local SQL Server, edit `Values.ConnectionStrings__DefaultConnection` in `src/NConnect.Api/local.settings.json` before running the database update. EF tooling must run from the API directory so it can read that file. The update applies the existing migrations to the configured database. Local settings are ignored by Git and excluded from publication; do not put secrets in frontend configuration.

## Local startup and Visual Studio

Run these commands in PowerShell 7 from the repository root under your normal Windows account (the encrypted test storage key belongs to that account).

```powershell
./scripts/Start-Local.ps1
```

This starts the existing LocalDB instance, Azurite, the Development API on port 7071, and the Debug frontend at **https://localhost:52594/login**. Sign in with email OTP. Password sign-in and password-based demo seeding are retired. The launcher neither seeds data nor runs migrations. The configured local database, test storage bucket, and production data are preserved.

Healthy services are reused. The launcher checks Development OTP configuration and required app WebAssembly files. If files are stale after a rebuild, restart the local services:

```powershell
./scripts/Start-Local.ps1 -Restart
```

Before using Visual Studio:

```powershell
./scripts/Start-Local.ps1 -Mode VisualStudio
```

This stops the NConnect frontend, keeps dependencies/API running, and leaves ports 52594/52595 available. In Solution Explorer, right-click **NConnect.Client → Set as Startup Project**, select the **NConnect.Client** launch profile, then press **F5**. Use a single startup project; do not start another API on port 7071. Stop Visual Studio debugging before switching back to background local mode. If API code changed, stop debugging and use `-Mode VisualStudio -Restart` to rebuild the API first.

```powershell
./scripts/Stop-Local.ps1                 # API, frontend, and our managed emulator
./scripts/Stop-Local.ps1 -Scope Frontend # Leave API and emulator running
```

Stop commands verify process ownership and refuse to stop an unknown application using these ports. The database is not stopped or deleted. A separately started emulator is left running. Service logs are `.local/local-<service>.stdout.log` and `.stderr.log`; these files and local credentials are ignored by Git. The B2 test key is decrypted only into the API runner environment, never written into launcher configuration.

Prerequisites: Windows, PowerShell 7, .NET SDK 8 and 10, SQL Server LocalDB, Functions Core Tools v4, Node.js, and Azurite. Existing temporary Node/Azurite installations on this machine are supported. New machines need local API settings and a configured test identity application; the launcher refuses remote database targets or production settings. To configure storage, follow the Backblaze guide below; never copy production keys into local settings.

Troubleshooting:

- **Address already in use:** stop debugging, then run Visual Studio mode before F5. If the owner is another application, stop it through that application; the launcher will report the port conflict.
- **Loading NConnect indefinitely / missing WebAssembly file:** restart with `-Restart`, then reload the browser. Do not rebuild over a running background frontend.
- **API build changed:** stop local services before building, then start again. Existing services are reused until explicitly restarted.
- **Storage unhealthy:** inspect the Azurite logs and ports 10000–10002. All three ports must be available or already served by your emulator.
- **HTTPS certificate warning:** trust the development certificate yourself using `dotnet dev-certs https --trust`. Email OTP uses the registered HTTPS callback on port 52594.
- **New database or schema changes:** apply migrations separately following the database instructions above. Startup never modifies schema or creates demo users.

Production remains on same-origin `/api`; the local frontend override applies only in Development on loopback addresses. These scripts do not publish or deploy anything.

## Careers and private uploads

The mobile careers screen contains Find a job and Hiring for every signed-in user. Hiring is restricted to the owner’s jobs. See [Backblaze setup and free-use limits](docs-backblaze.md) for private file storage, configuration, and the additive database migration. No release or deployment is part of these changes.

## Registration and administration

See [registration rules and admin setup](docs-administration.md) for Microsoft-hosted email OTP, optional approval, and environment separation.
