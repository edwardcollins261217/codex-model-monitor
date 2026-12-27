[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw 'Windows x64 with the .NET Framework C# compiler is required.'
}
Push-Location -LiteralPath $PSScriptRoot
try {
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'out'))
    $refs = @(
        '/r:System.Web.Extensions.dll', '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll', '/r:System.Xaml.dll',
        "/r:$framework\WPF\PresentationCore.dll",
        "/r:$framework\WPF\PresentationFramework.dll",
        "/r:$framework\WPF\WindowsBase.dll"
    )
    $sources = @('src\Monitor.cs','src\RuntimeLog.cs','src\App.cs','src\AssemblyInfo.cs')
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:out\CodexModelMonitor.exe /resource:src\Check.xaml,Check.xaml @refs @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    Get-Item -LiteralPath .\out\CodexModelMonitor.exe
} finally {
    Pop-Location
}
