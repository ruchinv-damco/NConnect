#requires -Version 7.0
[CmdletBinding()]
param([ValidateSet('All','Frontend')][string] $Scope = 'All')
. "$PSScriptRoot/Local-Common.ps1"
Stop-ProjectPort 52594
Stop-ProjectPort 52595
if ($Scope -eq 'All') {
    Stop-ProjectPort 7071
    # Only stop an emulator owned by our recorded launcher; never another project's emulator.
    $recordPath = Join-Path $stateDir 'local-azurite.launcher.json'
    if (Test-Path $recordPath) {
        $record = Get-Content $recordPath -Raw | ConvertFrom-Json
        $owner = Get-LocalProcess $record.Id
        if ((Test-ProjectProcess $owner) -and $owner.CreationDate.ToUniversalTime().ToString('o') -eq $record.Created) { Stop-ProcessTree $owner }
    }
}
Write-Host "Stopped NConnect local services ($Scope). Local data and production are unchanged."
