@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Microsoft .NET Framework compiler was not found.
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:anycpu /win32manifest:SoundDesk.manifest /out:SoundDesk.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll SoundDesk.cs
if errorlevel 1 (
  echo Build failed.
  pause
  exit /b 1
)
echo Built SoundDesk.exe
endlocal
