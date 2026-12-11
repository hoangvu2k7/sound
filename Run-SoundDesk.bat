@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoLogo -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0SoundDesk.ps1"
if errorlevel 1 (
  echo.
  echo SoundDesk could not start. Try launching this file as Administrator.
  pause
)
endlocal
