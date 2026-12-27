[CmdletBinding()]
param([string]$Python = 'python', [switch]$UI)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    & .\build.ps1 | Out-Null
    & $Python -B .\tests\fixtures.py
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create offline test data.' }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /codepage:65001 /optimize+ /platform:x64 /out:out\Checks.exe /r:System.Web.Extensions.dll src\Monitor.cs src\RuntimeLog.cs tests\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & .\out\Checks.exe
    if ($LASTEXITCODE -ne 0) { throw 'Offline checks failed.' }
    if ($UI) {
        $process = Start-Process -FilePath (Join-Path $root 'out\CodexModelMonitor.exe') -ArgumentList '--demo-check' -WindowStyle Hidden -PassThru
        if (!$process.WaitForExit(30000)) { throw 'UI check timed out.' }
        $result = Get-Content -LiteralPath .\out\ui-check.txt -Encoding UTF8
        $result
        if ($process.ExitCode -ne 0 -or ($result -match '^PASS ').Count -ne 19) { throw 'UI checks failed.' }
    }
} finally {
    Pop-Location
}
