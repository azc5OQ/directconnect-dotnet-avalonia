# Shared part of build.ps1 and build-android.ps1. The scripts load it with a dot, so the settings and functions apply to them.
# It prepares downloads for a Windows 10 or 11 machine with nothing installed and finds or downloads the .NET SDK into .tools.

$ErrorActionPreference = "Stop"
# The progress bar of Windows PowerShell slows downloads down many times over.
$ProgressPreference = "SilentlyContinue"
# Older Windows 10 builds do not offer TLS 1.2 to web servers by default, and the download servers require it.
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$Root = Split-Path -Parent $PSScriptRoot
$Tools = Join-Path $Root ".tools"
$Dist = Join-Path $Root "dist"
$AppName = "DC++ Avalonia"
$ExeName = "DcAvalonia"
$AppProject = Join-Path $Root "src\DcAvalonia.App\DcAvalonia.App.csproj"
$Version = ([xml](Get-Content (Join-Path $Root "Directory.Build.props"))).Project.PropertyGroup.Version | Select-Object -First 1
$LocalDotnetFolder = Join-Path $Tools "dotnet"
$LocalDotnet = Join-Path $LocalDotnetFolder "dotnet.exe"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

# Packages and the first-run files of the SDK stay in .tools, so deleting the project folder removes everything the build downloaded.
if (-not $env:NUGET_PACKAGES) { $env:NUGET_PACKAGES = Join-Path $Tools "nuget" }
if (-not $env:DOTNET_CLI_HOME) { $env:DOTNET_CLI_HOME = $Tools }
# NuGet also keeps a copy of every downloaded package file in its HTTP cache, by default in %LOCALAPPDATA%\NuGet\v3-cache.
# The first build writes about 700 MB there, so the cache is moved into .tools as well.
if (-not $env:NUGET_HTTP_CACHE_PATH) { $env:NUGET_HTTP_CACHE_PATH = Join-Path $Tools "nuget-http-cache" }
# The build tools write their temporary files into the folder named by TEMP, which is in the user profile by default.
# It is set to a folder in .tools for this build, so the build writes nothing outside the project folder.
$BuildTemp = Join-Path $Tools "tmp"
New-Item -ItemType Directory -Force $BuildTemp | Out-Null
$env:TEMP = $BuildTemp
$env:TMP = $BuildTemp

# Shows a numbered menu and returns the chosen value.
function Select-Option([string] $Prompt, [string] $Default, [string[]] $Options) {
    Write-Host ""
    Write-Host $Prompt
    for ($i = 0; $i -lt $Options.Count; $i++) {
        $marker = ""
        if ($Options[$i] -eq $Default) { $marker = " (default)" }
        Write-Host ("  {0}) {1}{2}" -f ($i + 1), $Options[$i], $marker)
    }
    while ($true) {
        $answer = Read-Host "Choice [$Default]"
        if ([string]::IsNullOrWhiteSpace($answer)) { return $Default }
        $number = 0
        if ([int]::TryParse($answer, [ref] $number) -and $number -ge 1 -and $number -le $Options.Count) { return $Options[$number - 1] }
        if ($Options -contains $answer) { return $answer }
        Write-Host "Enter a number from 1 to $($Options.Count)."
    }
}

# Asks a yes or no question where Enter means yes. -Yes on the command line answers yes without asking.
function Confirm-Step([string] $Prompt) {
    if ($Yes) { return $true }
    $answer = Read-Host "$Prompt [Y/n]"
    return [string]::IsNullOrWhiteSpace($answer) -or $answer -match '^(y|yes)$'
}

# Packs a folder into a zip with tar.exe, which writes '/' path separators that macOS and Linux unpack correctly.
# Compress-Archive of Windows PowerShell writes '\' separators, so it is only the fallback for Windows builds on old systems.
function New-Zip([string] $SourceFolder, [string] $Output, [bool] $WindowsOnly) {
    if (Test-Path $Output) { Remove-Item -Force $Output }
    $tar = Get-Command tar.exe -ErrorAction SilentlyContinue
    if ($tar) {
        & $tar.Source -a -c -f $Output -C (Split-Path -Parent $SourceFolder) (Split-Path -Leaf $SourceFolder)
        if ($LASTEXITCODE -ne 0) { throw "tar.exe failed with exit code $LASTEXITCODE" }
        return
    }
    if (-not $WindowsOnly) { throw "tar.exe is missing. It is part of Windows 10 version 1803 and later." }
    Compress-Archive -Path $SourceFolder -DestinationPath $Output
}

# Writes a .sha256 file in the format sha256sum reads, so downloads can be checked.
function Write-Checksum([string] $File) {
    $hash = (Get-FileHash -Algorithm SHA256 $File).Hash.ToLowerInvariant()
    Set-Content -Encoding ascii -Path "$File.sha256" -Value "$hash  $(Split-Path -Leaf $File)"
}

# Stops early with an explanation when the system or the folder cannot work.
function Assert-BuildMachine {
    $windowsVersion = [Environment]::OSVersion.Version
    if ($windowsVersion.Major -lt 10) { throw ".NET 10 needs Windows 10 or later. This computer runs Windows $windowsVersion." }
    # Windows PowerShell cannot write paths longer than 260 characters, and the deepest downloaded files lie about 150 characters below the project folder.
    if ($Root.Length -gt 100) {
        throw "The project folder path is $($Root.Length) characters long ($Root). Windows limits file paths to 260 characters and the downloaded tools use up to 160 of them inside the project folder. Move the project to a shorter folder, for example C:\dcpp-avalonia, and run the script again."
    }
}

# Downloads the .NET 10 SDK into .tools\dotnet after asking.
function Install-LocalDotnet {
    Write-Host ""
    Write-Host "The .NET 10 SDK can be downloaded into $LocalDotnetFolder (about 250 MB, about 1 GB on disk with the packages). Nothing is installed system-wide."
    if (-not (Confirm-Step "Download the .NET 10 SDK now?")) { throw "The build needs the .NET 10 SDK: https://dotnet.microsoft.com/download" }
    New-Item -ItemType Directory -Force $Tools | Out-Null
    $installer = Join-Path $Tools "dotnet-install.ps1"
    Write-Host "Downloading the .NET SDK installer script"
    Invoke-WebRequest -Uri "https://dot.net/v1/dotnet-install.ps1" -OutFile $installer -UseBasicParsing
    & $installer -Channel 10.0 -InstallDir $LocalDotnetFolder -NoPath
    if (-not (Test-Path $LocalDotnet)) { throw "The .NET SDK download did not finish. Check the internet connection and run the script again." }
}

# Returns the dotnet command to build with. An installed .NET 10 SDK is used unless -RequireLocal asks for the one in .tools,
# which the Android build needs because workloads can only be added to an SDK folder the user may write to.
function Get-Dotnet([bool] $RequireLocal) {
    $dotnet = $null
    $systemDotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($systemDotnet -and -not $RequireLocal) {
        $sdks = & $systemDotnet.Source --list-sdks 2>$null
        if ($sdks -match '^10\.') { $dotnet = $systemDotnet.Source }
    }
    if (-not $dotnet -and -not (Test-Path $LocalDotnet)) { Install-LocalDotnet }
    if (-not $dotnet) { $dotnet = $LocalDotnet }
    if ($dotnet -eq $LocalDotnet) {
        # The SDK in .tools is not registered anywhere, so the build tools are told where it is.
        $env:DOTNET_ROOT = $LocalDotnetFolder
        $env:PATH = "$LocalDotnetFolder;$env:PATH"
    }
    return $dotnet
}

# Opens Explorer at the result of a double-clicked build, so nobody has to look for the dist folder.
# It also removes the keys pressed while the build ran, so the key press the .bat script waits for afterwards is a new one.
function Show-Result([string] $Path) {
    Write-Host ""
    Write-Host "Done. The build is in $Path" -ForegroundColor Green
    if ($Interactive) {
        Start-Process explorer.exe -ArgumentList "/select,`"$Path`""
    }
    try { $Host.UI.RawUI.FlushInputBuffer() } catch { }
}
