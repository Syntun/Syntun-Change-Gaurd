$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

try {
    Write-Host 'Syntun Change Gaurd - first-time setup' -ForegroundColor Green
    Write-Host 'No API key or paid account is required. Internet is needed for installation only.'
    $runtimePath = Join-Path $PSScriptRoot '.venv\Scripts\python.exe'
    if (-not (Test-Path $runtimePath)) {
        $foundPython = $null
        $probe = "import sys,struct; assert (3,11)<=sys.version_info[:2]<=(3,13) and struct.calcsize('P')==8; print(sys.executable)"
        $launcher = Get-Command py.exe -ErrorAction SilentlyContinue
        if ($launcher) {
            foreach ($version in @('-3.13', '-3.12', '-3.11')) {
                try {
                    $candidate = & $launcher.Source $version -c $probe 2>$null
                    if ($LASTEXITCODE -eq 0 -and $candidate) { $foundPython = [string]($candidate | Select-Object -Last 1); break }
                } catch { }
            }
        }
        if (-not $foundPython) {
            $pythonCommand = Get-Command python.exe -ErrorAction SilentlyContinue
            if ($pythonCommand -and $pythonCommand.Source -notlike '*WindowsApps*') {
                try {
                    $candidate = & $pythonCommand.Source -c $probe 2>$null
                    if ($LASTEXITCODE -eq 0 -and $candidate) { $foundPython = [string]($candidate | Select-Object -Last 1) }
                } catch { }
            }
        }
        if (-not $foundPython) {
            throw 'Install Python 3.13 (64-bit) from https://www.python.org/downloads/windows/ . Enable the Python launcher and Add Python to PATH, then run Setup.bat again. Python 3.11/3.12 x64 also work; 3.14+ and 32-bit are not supported by this package.'
        }
        Write-Host ('Using Python: ' + $foundPython)
        & $foundPython -m venv (Join-Path $PSScriptRoot '.venv')
        if ($LASTEXITCODE -ne 0) { throw 'Could not create the private Python environment.' }
    }
    Write-Host 'Installing CPU libraries...' -ForegroundColor Cyan
    & $runtimePath -m pip install --disable-pip-version-check --only-binary=:all: -r (Join-Path $PSScriptRoot 'backend\requirements.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Library installation failed. Check your internet connection, then run Setup.bat again.' }
    Write-Host 'Downloading and verifying the local model (about 135 MB)...' -ForegroundColor Cyan
    & $runtimePath -u (Join-Path $PSScriptRoot 'backend\download_model.py')
    if ($LASTEXITCODE -ne 0) { throw 'Model download failed. Check access to huggingface.co, then run Setup.bat again. Start.bat can still run direct matching.' }
    Write-Host 'Running a model self-check...' -ForegroundColor Cyan
    & $runtimePath (Join-Path $PSScriptRoot 'backend\self_check.py')
    if ($LASTEXITCODE -ne 0) { throw 'Model self-check failed. If the error mentions DLL loading, install Microsoft Visual C++ Redistributable x64 from https://aka.ms/vs/17/release/vc_redist.x64.exe and try again.' }
    Write-Host 'Setup completed. Double-click Start.bat.' -ForegroundColor Green
    exit 0
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    Write-Host 'See README_FA.html for step-by-step help.'
    exit 1
}
