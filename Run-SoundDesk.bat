@echo off
setlocal
cd /d "%~dp0"
if not exist "%~dp0SoundDesk.exe" (
  echo SoundDesk.exe is missing. Download the app package or run Build-SoundDesk.bat.
  pause
  exit /b 1
)
start "" "%~dp0SoundDesk.exe"
endlocal
