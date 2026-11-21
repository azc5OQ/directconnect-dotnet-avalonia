@echo off
rem Builds DC++ Avalonia on Windows without Visual Studio or Rider.
rem It asks for the target system, architecture and format, and offers to download the .NET SDK when it is missing.
rem Unattended use: build-windows.bat -Os windows -Arch amd64 -Format zip -Yes
rem Without options, for example after a double-click, the window waits for a key press before it closes.
setlocal
rem Windows PowerShell is started by its full path, so the build also starts when the PATH variable does not contain its folder.
set "POWERSHELL=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if not exist "%POWERSHELL%" (
    echo Windows PowerShell was not found at %POWERSHELL%. The build needs it.
    if "%~1"=="" pause
    exit /b 1
)
"%POWERSHELL%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0build\build.ps1" %*
set RESULT=%ERRORLEVEL%
if "%~1"=="" pause
exit /b %RESULT%
