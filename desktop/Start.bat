@echo off
setlocal
cd /d "%~dp0"
if exist "runtime\python.exe" goto run
if not exist ".venv\Scripts\python.exe" (
  echo Please run Setup.bat first. See README_FA.html for help.
  pause
  exit /b 1
)
:run
if not exist "SyntunChangeGuard.exe" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build.ps1"
  if errorlevel 1 (
    pause
    exit /b 1
  )
)
start "" "%~dp0SyntunChangeGuard.exe"
