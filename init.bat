@echo off
setlocal
where pwsh >nul 2>&1
if errorlevel 1 goto powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File "%~dp0init.ps1" %*
exit /b %ERRORLEVEL%

:powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0init.ps1" %*
exit /b %ERRORLEVEL%
