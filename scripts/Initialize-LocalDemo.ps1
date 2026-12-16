#requires -Version 7.0
# Invoked by Seed-DemoData.ps1 for local setup only. Never drops a database.
[CmdletBinding()]
param([Parameter(Mandatory)][uri] $ApiBaseUrl)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or !$ApiBaseUrl.IsLoopback -or $ApiBaseUrl.Scheme -ne 'http') {
    throw 'Automatic local setup requires Windows LocalDB and a loopback HTTP API URL.'
}
$repo = Split-Path $PSScriptRoot -Parent
$apiProject = Join-Path $repo 'src/NConnect.Api'
$stateDir = Join-Path $repo '.local'
New-Item -ItemType Directory -Path $stateDir -Force | Out-Null
$settingsPath = Join-Path $apiProject 'local.settings.json'
if (!(Test-Path -LiteralPath $settingsPath)) {
    Copy-Item -LiteralPath (Join-Path $apiProject 'local.settings.example.json') -Destination $settingsPath
    Write-Host 'Created local.settings.json from the example.'
}
$settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json -AsHashtable
$connection = [Environment]::GetEnvironmentVariable('ConnectionStrings__DefaultConnection')
if (![string]::IsNullOrWhiteSpace($connection) -and $connection -ne $settings.Values['ConnectionStrings__DefaultConnection']) {
    throw 'The process connection-string override differs from local.settings.json. Align them or clear the override before local setup.'
}
if ([string]::IsNullOrWhiteSpace($connection)) { $connection = $settings.Values['ConnectionStrings__DefaultConnection'] }
if ([string]::IsNullOrWhiteSpace($connection)) { throw 'Set ConnectionStrings__DefaultConnection in local.settings.json.' }
$connectionParts = [System.Data.Common.DbConnectionStringBuilder]::new()
$connectionParts.set_ConnectionString($connection)
$server = if ($connectionParts.ContainsKey('Server')) { $connectionParts['Server'] } else { $connectionParts['Data Source'] }
if ($server -notmatch '^\(localdb\)\\([a-zA-Z0-9_-]+)$') {
    throw 'Automatic migrations are restricted to Windows LocalDB. Remote SQL targets are not permitted.'
}
$localInstance = $Matches[1]
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
$pwsh = (Get-Command pwsh -ErrorAction Stop).Source
$sqlLocalDb = (Get-Command SqlLocalDB.exe -ErrorAction Stop).Source
$func = Get-Command func -ErrorAction SilentlyContinue
if ($func) { $funcExe = $func.Source }
else {
    $releases = Join-Path $env:LOCALAPPDATA 'AzureFunctionsTools/Releases'
    $funcExe = Get-ChildItem -LiteralPath $releases -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^4\.\d+\.\d+$' } |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'cli_x64/func.exe' } |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$funcExe) { throw 'Install Azure Functions Core Tools v4 (or the Visual Studio Azure workload), then rerun.' }

function Test-LocalPort([int] $Port) {
    $client = [Net.Sockets.TcpClient]::new()
    try { return $client.ConnectAsync('127.0.0.1', $Port).Wait(300) -and $client.Connected }
    catch { return $false }
    finally { $client.Dispose() }
}
function Test-LocalHttp([string] $Url, [int] $ExpectedStatus) {
    try {
        $response = Invoke-WebRequest $Url -SkipHttpErrorCheck -TimeoutSec 10
        Write-Verbose "Readiness $Url returned HTTP $($response.StatusCode); expecting $ExpectedStatus."
        return [int]$response.StatusCode -eq $ExpectedStatus
    }
    catch { Write-Verbose "Readiness $Url failed: $($_.Exception.Message)"; return $false }
}
function Wait-LocalService([scriptblock] $Probe, [string] $Name, [Diagnostics.Process] $Process) {
    $deadline = [DateTime]::UtcNow.AddSeconds(90)
    do {
        if (& $Probe) { return }
        if ($Process.HasExited) { throw "$Name exited. See .local/$Name.stderr.log and .local/$Name.stdout.log." }
        Start-Sleep -Seconds 1
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "$Name did not become ready within 90 seconds. See its logs in .local/."
}
function Start-LocalService([string] $Name, [string] $Executable, [string[]] $Arguments, [string] $WorkingDirectory, [hashtable] $EnvironmentValues = @{}) {
    $configPath = Join-Path $stateDir "$Name.process.json"
    @{ Executable=$Executable; Arguments=$Arguments; WorkingDirectory=$WorkingDirectory; Environment=$EnvironmentValues } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $configPath
    # A structured JSON file avoids interpolating shell commands or credentials.
    $runnerPath = Join-Path $stateDir "$Name.runner.ps1"
    @'
param([string] $ConfigPath)
$ErrorActionPreference = 'Stop'
$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json -AsHashtable
Set-Location -LiteralPath $config.WorkingDirectory
foreach ($key in $config.Environment.Keys) { [Environment]::SetEnvironmentVariable($key, $config.Environment[$key], 'Process') }
$serviceArguments = @($config.Arguments)
& $config.Executable @serviceArguments
exit $LASTEXITCODE
'@ | Set-Content -LiteralPath $runnerPath
    $process = Start-Process -FilePath $pwsh -ArgumentList @('-NoProfile', '-File', "`"$runnerPath`"", '-ConfigPath', "`"$configPath`"") -WindowStyle Hidden -PassThru -WorkingDirectory $WorkingDirectory `
        -RedirectStandardOutput (Join-Path $stateDir "$Name.stdout.log") -RedirectStandardError (Join-Path $stateDir "$Name.stderr.log")
    Set-Content -LiteralPath (Join-Path $stateDir "$Name.pid") -Value $process.Id
    return $process
}

# Fail before migrations if another service owns the requested port.
$apiProbeUrl = $ApiBaseUrl.AbsoluteUri.TrimEnd('/') + '/feed'
$apiReady = Test-LocalHttp $apiProbeUrl 401
if (!$apiReady -and (Test-LocalPort $ApiBaseUrl.Port)) { throw 'The API port is occupied by an unrecognized or unready service. Stop it, then rerun.' }

$instances = & $sqlLocalDb info
if ($LASTEXITCODE -ne 0) { throw 'Unable to list LocalDB instances.' }
if ($instances -notcontains $localInstance) {
    & $sqlLocalDb create $localInstance | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Unable to create the LocalDB instance.' }
}
& $sqlLocalDb start $localInstance | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Unable to start LocalDB.' }

$toolDir = Join-Path $stateDir 'tools'
$ef = Join-Path $toolDir 'dotnet-ef.exe'
if (!(Test-Path -LiteralPath $ef)) {
    & $dotnet tool install dotnet-ef --version 8.0.34 --tool-path $toolDir | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'EF Core tool installation failed.' }
}
Push-Location -LiteralPath $apiProject
try {
    if (!$apiReady) {
        & $dotnet build | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'API build failed.' }
    }
    & $ef database update --no-build | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Database creation/migration failed.' }
}
finally { Pop-Location }

$storage = $settings.Values['AzureWebJobsStorage']
if ($storage -eq 'UseDevelopmentStorage=true') {
    $storagePorts = @(10000,10001,10002 | Where-Object { Test-LocalPort $_ })
    if ($storagePorts.Count -eq 0) {
        $azurite = Get-Command azurite -ErrorAction SilentlyContinue
        $azuriteExe = if ($azurite) { $azurite.Source } else { Join-Path $env:TEMP 'nconnect-azurite/node_modules/.bin/azurite.cmd' }
        if (!(Test-Path -LiteralPath $azuriteExe)) { throw 'Install Azurite (npm install --global azurite), then rerun.' }
        $extraEnvironment = @{}
        $tempNodeRoot = Join-Path $env:TEMP 'nconnect-node'
        $node = Get-Command node -ErrorAction SilentlyContinue
        if (!$node) {
            $nodeExe = Get-ChildItem -LiteralPath $tempNodeRoot -Filter node.exe -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
            if (!$nodeExe) { throw 'Install Node.js to start Azurite, then rerun.' }
            $extraEnvironment['PATH'] = "$($nodeExe.DirectoryName);$env:PATH"
        }
        $storageProcess = Start-LocalService -Name azurite -Executable $azuriteExe -Arguments @('--silent','--location',(Join-Path $stateDir 'azurite-data')) -WorkingDirectory $repo -EnvironmentValues $extraEnvironment
        Wait-LocalService -Name azurite -Process $storageProcess -Probe { (Test-LocalPort 10000) -and (Test-LocalPort 10001) -and (Test-LocalPort 10002) }
    }
    elseif ($storagePorts.Count -ne 3) { throw 'Only some Azurite ports are available. Start or stop your existing emulator, then rerun.' }
}

$apiStatus = 'Reused existing service'
if (!$apiReady) {
    $apiOutput = Join-Path $apiProject 'bin/Debug/net8.0'
    $apiProcess = Start-LocalService -Name api -Executable $funcExe -Arguments @('start','--port',[string]$ApiBaseUrl.Port,'--no-build') -WorkingDirectory $apiOutput
    Wait-LocalService -Name api -Process $apiProcess -Probe { Test-LocalHttp $apiProbeUrl 401 }
    $apiStatus = "Started (launcher PID $($apiProcess.Id))"
}
$frontendStatus = 'Reused existing service'
if (!(Test-LocalHttp 'http://localhost:52595/' 200)) {
    if ((Test-LocalPort 52595) -or (Test-LocalPort 52594)) { throw 'Frontend port 52594/52595 is already occupied. Stop that service, then rerun.' }
    $frontend = Start-LocalService -Name frontend -Executable $dotnet -Arguments @('run','--project',(Join-Path $repo 'src/NConnect.Client'),'--launch-profile','NConnect.Client') -WorkingDirectory $repo
    Wait-LocalService -Name frontend -Process $frontend -Probe { Test-LocalHttp 'http://localhost:52595/' 200 }
    $frontendStatus = "Started (launcher PID $($frontend.Id))"
}
Write-Host "Local API: $($ApiBaseUrl.AbsoluteUri) ($apiStatus)"
Write-Host 'Frontend: https://localhost:52594/login (HTTP alternative: http://localhost:52595/login)'
Write-Host "Service logs and launcher PIDs: $stateDir"
[pscustomobject]@{ LocalApi=$apiStatus; LocalFrontend=$frontendStatus; LocalUrl='https://localhost:52594/login' }
