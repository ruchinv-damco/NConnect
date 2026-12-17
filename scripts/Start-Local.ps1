#requires -Version 7.0
[CmdletBinding()]
param([ValidateSet('Local','VisualStudio')][string] $Mode = 'Local', [switch] $Restart)
. "$PSScriptRoot/Local-Common.ps1"
if (!$IsWindows) { throw 'This local setup requires Windows and SQL Server LocalDB.' }
New-Item -ItemType Directory -Path $stateDir -Force | Out-Null
$settings = Get-Content (Join-Path $repo 'src/NConnect.Api/local.settings.json') -Raw | ConvertFrom-Json -AsHashtable
if ($settings.Values.App__Environment -ne 'Development' -or $settings.Values.B2__Environment -ne 'Development') { throw 'Only Development app and test storage settings are allowed.' }
$connection = [System.Data.Common.DbConnectionStringBuilder]::new()
$connection.set_ConnectionString($settings.Values.ConnectionStrings__DefaultConnection)
$server = if ($connection.ContainsKey('Server')) { $connection['Server'] } else { $connection['Data Source'] }
if ($server -notmatch '^\(localdb\)\\([a-zA-Z0-9_-]+)$') { throw 'Only LocalDB is allowed; remote databases are never started or modified.' }
$instance = $Matches[1]
foreach ($key in @($settings.Values.Keys | Where-Object { $_ -match '^(ConnectionStrings__|App__|B2__|Entra__|AzureWebJobsStorage$)' })) {
    $override = [Environment]::GetEnvironmentVariable($key)
    if ($override -and $override -ne $settings.Values[$key]) { throw "Conflicting environment override: $key. Clear it before local startup." }
}
if ([Environment]::GetEnvironmentVariable('B2__ApplicationKey')) { throw 'Clear B2__ApplicationKey from the parent environment; the local runner uses only the encrypted test key.' }
if ($Restart) { & "$PSScriptRoot/Stop-Local.ps1" }
if ($Mode -eq 'VisualStudio') { & "$PSScriptRoot/Stop-Local.ps1" -Scope Frontend }
& SqlLocalDB.exe start $instance | Out-Host
if ($LASTEXITCODE) { throw 'Unable to start the configured LocalDB instance.' }
if ($settings.Values.AzureWebJobsStorage -ne 'UseDevelopmentStorage=true') { throw 'This launcher requires the local Azurite storage emulator.' }
$ports = @(10000,10001,10002 | Where-Object { @(Get-Listener $_).Count -gt 0 })
if ($ports.Count -eq 0) {
    $node = Get-Command node -ErrorAction SilentlyContinue
    $nodeExe = if ($node) { $node.Source } else { Get-ChildItem "$env:TEMP/nconnect-node/*/node.exe" | Select-Object -First 1 -ExpandProperty FullName }
    $azurite = Get-Command azurite -ErrorAction SilentlyContinue
    $azuriteJs = if ($azurite) { Join-Path (Split-Path $azurite.Source) 'node_modules/azurite/dist/src/azurite.js' } else { "$env:TEMP/nconnect-azurite/node_modules/azurite/dist/src/azurite.js" }
    if (!$nodeExe -or !(Test-Path $azuriteJs)) { throw 'Install Node.js and Azurite, then retry.' }
    Start-ServiceProcess azurite $nodeExe @($azuriteJs,'--silent','--location',(Join-Path $stateDir 'azurite-data')) $repo
    Wait-Service { @(10000,10001,10002 | Where-Object { @(Get-Listener $_).Count -gt 0 }).Count -eq 3 } azurite
} elseif ($ports.Count -ne 3) { throw 'Azurite ports are partially occupied. Stop or repair the existing emulator.' }
$apiOwners = @(Get-Listener 7071)
if ($apiOwners.Count -gt 0) {
    $identityPath = Join-Path $stateDir 'local-api.identity.json'
    $identity = if (Test-Path $identityPath) { Get-Content $identityPath -Raw | ConvertFrom-Json } else { $null }
    foreach ($ownerId in $apiOwners) {
        $owner = Get-LocalProcess $ownerId
        if (!$identity -or $identity.Id -ne $ownerId -or $identity.Created -ne $owner.CreationDate.ToString('o')) { throw 'API port 7071 is owned by an unmanaged service. Stop it through its owning application first.' }
    }
}
if ($apiOwners.Count -eq 0) {
    & dotnet build (Join-Path $repo 'src/NConnect.Api') -c Debug --nologo | Out-Host
    if ($LASTEXITCODE) { throw 'API build failed.' }
    $func = Get-Command func -ErrorAction SilentlyContinue
    $funcExe = if ($func) { $func.Source } else { Get-ChildItem "$env:LOCALAPPDATA/AzureFunctionsTools/Releases/*/cli_x64/func.exe" | Where-Object { $_.Directory.Parent.Name -match '^4\.\d+\.\d+$' } | Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName }
    if (!$funcExe) { throw 'Install Azure Functions Core Tools v4.' }
    Start-ServiceProcess api $funcExe @('start','--port','7071','--no-build') (Join-Path $repo 'src/NConnect.Api/bin/Debug/net8.0')
    Wait-Service { Test-Http 'http://localhost:7071/api/auth/config' } api
    $owner = Get-LocalProcess (@(Get-Listener 7071)[0])
    @{Id=$owner.ProcessId;Created=$owner.CreationDate.ToString('o')} | ConvertTo-Json | Set-Content (Join-Path $stateDir 'local-api.identity.json')
}
$auth = Invoke-RestMethod 'http://localhost:7071/api/auth/config' -TimeoutSec 5
if ($auth.Environment -ne 'Development' -or !$auth.OtpEnabled -or $auth.LocalPasswordEnabled) { throw 'Local API must use Development email OTP only.' }
if ($Mode -eq 'VisualStudio') {
    Write-Host 'Dependencies and API ready. In Visual Studio choose NConnect.Client as the single startup project, select NConnect.Client, then press F5.'
    Write-Host 'Frontend ports 52594/52595 are free. Do not launch a second frontend or API.'
    return
}
if (@(Get-Listener 52594).Count -eq 0 -and @(Get-Listener 52595).Count -eq 0) {
    & dotnet build (Join-Path $repo 'src/NConnect.Client') -c Debug --nologo | Out-Host
    if ($LASTEXITCODE) { throw 'Client build failed.' }
    Start-ServiceProcess frontend (Get-Command dotnet).Source @('run','--no-build','--configuration','Debug','--project',(Join-Path $repo 'src/NConnect.Client'),'--launch-profile','NConnect.Client') $repo
    Wait-Service { Test-Http 'http://localhost:52595/' } frontend
}
foreach ($port in 52594,52595) {
    foreach ($ownerId in (Get-Listener $port)) { if (!(Test-ProjectProcess (Get-LocalProcess $ownerId))) { throw "Port $port is owned by another application; nothing was stopped." } }
}
$assets = @(Get-ChildItem (Join-Path $repo 'src/NConnect.Client/bin/Debug/net10.0/wwwroot/_framework/NConnect.*.wasm'))
if ($assets.Count -lt 2) { throw 'Debug app assets are missing. Stop debugging and run Start-Local.ps1 -Restart.' }
foreach ($asset in $assets) {
    if (!(Test-Http "http://localhost:52595/_framework/$($asset.Name)")) { throw 'Stale frontend assets detected. Run ./scripts/Start-Local.ps1 -Restart.' }
}
Write-Host 'Ready: https://localhost:52594/login (email OTP, test database and test storage).'
Write-Host 'Use ./scripts/Start-Local.ps1 -Mode VisualStudio before switching to F5.'
