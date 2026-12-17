#requires -Version 7.0
param([Parameter(Mandatory)][string] $Configuration)
$ErrorActionPreference = 'Stop'
$config = Get-Content -LiteralPath $Configuration -Raw | ConvertFrom-Json
Set-Location -LiteralPath $config.Directory
$secure = $null
$pointer = [IntPtr]::Zero
try {
    if ($config.Name -eq 'api') {
        $keyPath = Join-Path (Split-Path $Configuration) 'b2-test-key.dpapi'
        if (Test-Path $keyPath) {
            $secure = (Get-Content $keyPath -Raw).Trim() | ConvertTo-SecureString
            $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
            $env:B2__ApplicationKey = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
        }
    }
    $arguments = @($config.Arguments)
    & $config.Executable @arguments
    exit $LASTEXITCODE
} finally {
    if ($pointer -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
    if ($secure) { $secure.Dispose() }
    if ($config.Name -eq 'api') { Remove-Item Env:B2__ApplicationKey -ErrorAction SilentlyContinue }
}
