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

## Start both projects

Start Azurite first (VS Code **Azurite: Start**, or `azurite` from a separate terminal). Although the HTTP triggers work without storage, the tested Functions host reports unhealthy storage without a running emulator. The example uses `AzureWebJobsStorage=UseDevelopmentStorage=true`. See [Microsoft's local settings reference](https://learn.microsoft.com/azure/azure-functions/functions-develop-local).

On the test machine, Node and Azurite were installed in temporary folders without changing global tools. To restart that emulator while these folders still exist:

```powershell
$env:PATH = "$env:TEMP/nconnect-node/node-v22.24.0-win-x64;$env:PATH"
& "$env:TEMP/nconnect-azurite/node_modules/.bin/azurite.cmd" --silent --location "$env:TEMP/nconnect-azurite-data"
```

Terminal 1, from the repository root:

```powershell
Set-Location src/NConnect.Api
func start --port 7071
```

Wait for the host to list `Register` at `http://localhost:7071/api/auth/register`.

If `func` is not on PATH, Visual Studio's installation can be invoked directly. On the machine used to verify this setup:

```powershell
& "$env:LOCALAPPDATA/AzureFunctionsTools/Releases/4.134.0/cli_x64/func.exe" start --port 7071
```

The version directory can differ on other machines. If newer Core Tools recommends `dotnet run` for isolated projects, put its CLI directory on the current terminal's PATH before using that command.

Terminal 2, from the repository root:

```powershell
dotnet run --project src/NConnect.Client --launch-profile NConnect.Client
```

Open **https://localhost:52594/login**, choose **Join Community**, and submit the form. The default development invite code is `NCONNECT-2026`. Successful signup creates a database record and opens the feed. Stop each process with Ctrl+C. The HTTP alternative is `http://localhost:52595/login`; HTTPS was used for the successful browser test because debug-symbol downloads failed over HTTP on the test machine.

The Development frontend configuration points to `http://localhost:7071/`, including the trailing slash. If you change the API port, also update `src/NConnect.Client/wwwroot/appsettings.Development.json`. If you change the frontend port, update the allowed origins in the API's `local.settings.json`, then restart both processes. CORS allows the two explicit local frontend origins only.

## Troubleshooting

- **405 from port 52595:** restart the frontend using the Development launch profile and reload the page. In browser Network tools, registration should POST to port **7071**, not **52595**.
- **Unable to reach the server:** ensure the Functions host is running and check its startup output and CORS configuration.
- **Server error:** inspect Terminal 1 for the exception. Confirm SQL Server is running, the connection string targets your local database, and migrations have been applied.
- **Storage startup error:** start Azurite before the Functions host.
- **NuGet configuration permission errors in an agent sandbox:** run the local build from your normal user terminal; do not change filesystem permissions. The complete solution build passed outside the restricted sandbox.
- **EF tooling unavailable:** the verification installed it without changing global tools: `dotnet tool install dotnet-ef --version 8.0.* --tool-path "$env:TEMP/nconnect-tools"`. From the API directory, run `& "$env:TEMP/nconnect-tools/dotnet-ef.exe" database update`.
- **HTTPS certificate error:** use the HTTP frontend URL above, or configure a trusted development certificate with `dotnet dev-certs https --trust`.

## Production

The API address override applies only in Development on a loopback frontend address. Production continues to use same-origin `/api` requests. These local setup steps do not publish or deploy anything.

## Recreate demo data

Use PowerShell 7 from the repository root:

```powershell
./scripts/Seed-DemoData.ps1 -Target Local
./scripts/Seed-DemoData.ps1 -Target Azure
```

`-Target Local` now sets up the local database and services before seeding. It creates `local.settings.json` from the example if missing, starts the configured Windows LocalDB instance (creating the instance if needed), installs EF Core 8 tooling into the ignored `.local/tools/` directory if necessary, builds the API when it is not running, and applies the existing migrations. A missing database is created; existing data is preserved. It then starts the API, Azurite if configured and not already running, and the frontend as hidden background processes, or reuses the existing services. The command prints the API and frontend addresses. Windows, PowerShell 7, .NET SDKs/runtimes, SQL Server LocalDB, Functions Core Tools v4, and Azurite/Node.js must be installed. Initial tool installation and builds need NuGet access.

The script seeds five regular users, six `[Demo]` job openings, and four `[Demo]` seeker posts through the API. Credentials are documented in `TEST-USERS.txt`; the temporary moderation account with an unknown password is not recreated. The five known accounts also exist on Azure. `-Target Azure` only seeds through the Azure API; it does not run migrations or start local services.

Repeated sequential runs reuse users and skip matching posts (owner, type, title, and company for jobs). Existing content and passwords are never changed. A password mismatch, existing duplicates, or a potentially truncated duplicate lookup stops the script. Run only one seed process at a time; the API does not enforce post uniqueness across concurrent requests. A timeout can be followed by another run, which checks for a saved record before creating it again.

Use `-InviteCode` if the configured invite code differs, or `-ApiBaseUrl 'http://localhost:7072/api/'` for another local API port (also adjust the frontend's Development API address as described above). Local automatic setup accepts only loopback HTTP API URLs and LocalDB connection strings; a conflicting process connection-string override stops setup. Azure URLs must use HTTPS. Tokens are never printed. Neither mode drops databases, deploys code, or copies local database files to Azure.

Service logs, launcher PID files, and EF tools are under `.local/`, which Git ignores. The processes remain running after seeding; rerunning the command reuses them. To stop a service, use Task Manager to end the recorded launcher and its child processes, or use `taskkill /PID <launcher-pid> /T` from a terminal. Stop the local API before rebuilding changed API code; rerun the command afterward. API startup failures point to `.local/api.stderr.log` and `.local/api.stdout.log`; frontend logs use the `frontend` prefix. Functions Core Tools is found on PATH or in Visual Studio's per-user v4 installation. The previous test machine's temporary Azurite/Node folders are used as a fallback if they still exist; otherwise install Azurite/Node.js normally. If HTTPS is not trusted, use the printed HTTP URL or configure your development certificate.

Local `.bak` backups belong in `local-backups/`, which Git ignores. If the local database has been removed, run the local seed command to recreate it, or restore a backup using SQL Server tools. Neither backup files nor SQL data files should be committed.
