@echo off
rem Double-click launcher for CCZU-WiFi-Connect.ps1 (no exe needed).
rem Default: opens a browser page. Add -Console to run in this window instead.
if not exist "%~dp0CCZU-WiFi-Connect.ps1" (
  echo.
  echo   Cannot find CCZU-WiFi-Connect.ps1 next to this file.
  echo   You probably ran this from inside the zip. Please:
  echo   right-click the zip, choose "Extract All", then run it from the extracted folder.
  echo.
  pause
  exit /b 1
)
if /i "%~1"=="-Console" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0CCZU-WiFi-Connect.ps1" -Console
  if errorlevel 1 pause
) else (
  start "" /min powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0CCZU-WiFi-Connect.ps1"
)
