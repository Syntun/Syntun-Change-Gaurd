$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    if (-not (Test-Path $compiler)) { throw 'Install .NET Framework 4.8 or build the solution with Visual Studio 2022.' }
    $sourceFiles = @(Get-ChildItem (Join-Path $PSScriptRoot 'src\*.cs') | ForEach-Object { $_.FullName })
    & $compiler /nologo /target:winexe /win32icon:assets\Syntun.ico /optimize+ /codepage:65001 /out:SyntunChangeGuard.exe /r:System.dll /r:System.Core.dll /r:System.Data.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll $sourceFiles
    if ($LASTEXITCODE -ne 0) { throw 'Build failed. Close the application and inspect the errors above.' }
    Write-Host 'Build succeeded: SyntunChangeGuard.exe' -ForegroundColor Green
    exit 0
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
