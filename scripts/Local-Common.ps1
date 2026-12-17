# Shared local-only process management. No database migrations or seeding.
#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$stateDir = Join-Path $repo '.local'
function Get-Listener([int] $Port) {
    @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique)
}
function Get-LocalProcess([int] $ProcessId) {
    Get-CimInstance Win32_Process -Filter "ProcessId=$ProcessId" -ErrorAction SilentlyContinue
}
function Test-ProjectProcess($Process) {
    $Process -and $Process.CommandLine -and $Process.CommandLine.Contains($repo, [StringComparison]::OrdinalIgnoreCase)
}
function Stop-ProjectPort([int] $Port) {
    foreach ($processId in (Get-Listener $Port)) {
        $owner = Get-LocalProcess $processId
        if (!(Test-ProjectProcess $owner)) {
            # Core Tools runs from the API directory; verify its recorded process identity.
            $recordPath = Join-Path $stateDir 'local-api.identity.json'
            $record = if (Test-Path $recordPath) { Get-Content $recordPath -Raw | ConvertFrom-Json } else { $null }
            if (!$record -or $record.Id -ne $processId -or $record.Created -ne $owner.CreationDate.ToString('o')) {
                throw "Port $Port belongs to PID $processId, which is not a verified NConnect background service. Stop it in its owning application."
            }
        }
        Stop-ProcessTree $owner
    }
}
function Stop-ProcessTree($RootProcess) {
    # Snapshot children first, and recheck identity to avoid killing a reused PID.
    foreach ($child in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($RootProcess.ProcessId)")) { Stop-ProcessTree $child }
    $current = Get-LocalProcess $RootProcess.ProcessId
    if ($current -and $current.CreationDate -eq $RootProcess.CreationDate) { Stop-Process -Id $current.ProcessId -Force -ErrorAction Stop }
}
function Test-Http([string] $Url) {
    try { (Invoke-WebRequest $Url -TimeoutSec 3 -SkipHttpErrorCheck).StatusCode -eq 200 } catch { $false }
}
function Wait-Service([scriptblock] $Probe, [string] $Name) {
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    while (!(& $Probe)) {
        if ([DateTime]::UtcNow -gt $deadline) { throw "$Name did not become ready. Inspect .local/local-$Name.stdout.log and .stderr.log." }
        Start-Sleep -Milliseconds 500
    }
}
function Start-ServiceProcess([string] $Name, [string] $Executable, [string[]] $Arguments, [string] $Directory) {
    $configuration = Join-Path $stateDir "local-$Name.json"
    @{Name=$Name;Executable=$Executable;Arguments=$Arguments;Directory=$Directory} | ConvertTo-Json | Set-Content $configuration
    $runner = Join-Path $PSScriptRoot 'Run-LocalService.ps1'
    $process = Start-Process (Get-Command pwsh).Source -ArgumentList @('-NoProfile','-File',"`"$runner`"",'-Configuration',"`"$configuration`"") -WorkingDirectory $repo -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $stateDir "local-$Name.stdout.log") -RedirectStandardError (Join-Path $stateDir "local-$Name.stderr.log")
    $identity = Get-LocalProcess $process.Id
    @{Id=$process.Id;Created=$identity.CreationDate.ToUniversalTime().ToString('o')} | ConvertTo-Json | Set-Content (Join-Path $stateDir "local-$Name.launcher.json")
}
