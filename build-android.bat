@echo off
rem Builds the Android app of DC++ Avalonia as an APK on Windows, without Visual Studio or Android Studio.
rem It downloads the .NET SDK with the Android workload, a Java JDK and the Android SDK into .tools, then builds.
rem The APK is meant for tablets and shows the desktop layout. Phones show it smaller through the interface size.
rem Unattended use: build-android.bat -Arch arm64 -Yes   (-Yes also accepts the Android SDK license)
rem Without options, for example after a double-click, the window waits for a key press before it closes.
setlocal
rem Windows PowerShell is started by its full path, so the build also starts when the PATH variable does not contain its folder.
set "POWERSHELL=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if not exist "%POWERSHELL%" (
    echo Windows PowerShell was not found at %POWERSHELL%. The build needs it.
    if "%~1"=="" pause
    exit /b 1
)
"%POWERSHELL%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0build\build-android.ps1" %*
set RESULT=%ERRORLEVEL%
if "%~1"=="" pause
exit /b %RESULT%
