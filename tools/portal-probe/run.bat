@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo.
echo  Campus portal probe - read-only, no account or password needed.
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0probe.ps1"
echo.
pause
