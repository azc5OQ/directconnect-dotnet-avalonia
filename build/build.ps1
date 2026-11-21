# Builds DC++ Avalonia for Windows, Linux or macOS without an IDE.
# build-windows.bat in the repository root starts this script.
# It works on a Windows 10 or 11 machine with nothing installed: the .NET SDK and all packages are downloaded into .tools.
# Run it without parameters for questions, or pass -Os, -Arch, -Format and -Yes for unattended builds.
param(
    [ValidateSet("", "windows", "linux", "macos")] [string] $Os = "",
    [ValidateSet("", "amd64", "i386", "arm64")] [string] $Arch = "",
    [string] $Format = "",
    [switch] $Yes
)

trap {
    Write-Host ""
    Write-Host "The build failed: $_" -ForegroundColor Red
    # Removes the keys pressed while the build ran. The .bat script waits for a key press before it closes the window,
    # and a key pressed earlier would end that wait at once, before the message above can be read.
    # The line is written here and not as a function of common.ps1, because this block also runs when common.ps1 fails to load.
    try { $Host.UI.RawUI.FlushInputBuffer() } catch { }
    exit 1
}

$Interactive = $PSBoundParameters.Count -eq 0
. (Join-Path $PSScriptRoot "common.ps1")
Assert-BuildMachine

$hostArch = "amd64"
if ($env:PROCESSOR_ARCHITECTURE -eq "ARM64") { $hostArch = "arm64" }

# 1. Operating system
if ($Os -eq "") { $Os = Select-Option "Which operating system is the build for?" "windows" @("windows", "linux", "macos") }

# 2. Architecture. .NET has 32-bit builds only for Windows.
$archOptions = @("amd64", "arm64")
if ($Os -eq "windows") { $archOptions = @("amd64", "i386", "arm64") }
if ($Arch -eq "") {
    if ($Os -ne "windows") { Write-Host ""; Write-Host "Note: .NET has no 32-bit (i386) runtime for $Os, so amd64 and arm64 are offered." }
    $Arch = Select-Option "Which architecture?" $hostArch $archOptions
}
if ($archOptions -notcontains $Arch) { throw "Architecture $Arch is not available for $Os. Choose one of: $($archOptions -join ', ')" }

# 3. Output format. AppImage needs Linux tools, dmg and code signing need macOS tools.
$formatOptions = switch ($Os) {
    "windows" { @("folder", "zip") }
    "linux" { @("folder", "tar.gz") }
    "macos" { @("app", "zip") }
}
if ($Format -eq "") {
    if ($Os -eq "linux") { Write-Host ""; Write-Host "Note: an AppImage can only be built on Linux. Run build-linux.sh there, or in WSL, for an AppImage." }
    if ($Os -eq "macos") { Write-Host ""; Write-Host "Note: a dmg can only be built on a Mac. Run build-mac.sh there for a dmg." }
    $Format = Select-Option "Which output format?" $formatOptions[0] $formatOptions
}
if ($formatOptions -notcontains $Format) { throw "Format $Format is not available for $Os on Windows. Choose one of: $($formatOptions -join ', ')" }

# 4. .NET SDK. An installed .NET 10 SDK is used, otherwise one is downloaded into .tools\dotnet.
$dotnet = Get-Dotnet $false

$ridOs = @{ windows = "win"; linux = "linux"; macos = "osx" }[$Os]
$ridArch = @{ amd64 = "x64"; i386 = "x86"; arm64 = "arm64" }[$Arch]
$rid = "$ridOs-$ridArch"
$outName = "dcpp-avalonia-$Version-$Os-$Arch"
$publishDir = Join-Path $Dist ".publish\$outName"

Write-Host ""
Write-Host "Building $AppName $Version for $Os $Arch ($rid) as $Format"
Write-Host "The first build downloads the packages the project uses into $env:NUGET_PACKAGES."
if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
New-Item -ItemType Directory -Force $Dist | Out-Null
# Without build servers no compiler process keeps running after the build and holds files in .tools.
& $dotnet publish $AppProject -c Release -r $rid --self-contained true --disable-build-servers -p:DebugType=None -p:DebugSymbols=false -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

# Replaces the program files in a build folder with the new build. The folders "data" and "downloads" stay,
# because the client keeps its settings and downloaded files there when it is started from this folder.
function Copy-Fresh([string] $Source, [string] $Target) {
    # Windows does not let files of a running program be replaced. The check comes before anything is removed,
    # so a build never leaves a folder with only a part of its files.
    $running = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith("$Target\", [StringComparison]::OrdinalIgnoreCase) }
    if ($running) {
        throw "The client is running from $Target, so its files cannot be replaced. Close the client and run the build again. Nothing in that folder was changed."
    }
    if (Test-Path $Target) {
        Get-ChildItem -Force $Target | Where-Object { @("data", "downloads") -notcontains $_.Name } | Remove-Item -Recurse -Force
    }
    New-Item -ItemType Directory -Force $Target | Out-Null
    Copy-Item -Recurse -Force (Join-Path $Source "*") $Target
}

$result = $null
switch ($Os) {
    "windows" {
        $folder = Join-Path $Dist $outName
        Copy-Fresh $publishDir $folder
        $result = $folder
        if ($Format -eq "zip") {
            $result = Join-Path $Dist "$outName.zip"
            # The archive is packed from the publish output, so it never contains the "data" and "downloads" folders of a client that was started from the build folder.
            New-Zip $publishDir $result $true
            Write-Checksum $result
        }
    }
    "linux" {
        $folder = Join-Path $Dist $outName
        Copy-Item (Join-Path $Root "packaging\linux\dcavalonia.desktop") $publishDir
        Copy-Item (Join-Path $Root "packaging\icons\dcavalonia-256.png") (Join-Path $publishDir "dcavalonia.png")
        Copy-Fresh $publishDir $folder
        $result = $folder
        if ($Format -eq "tar.gz") {
            $result = Join-Path $Dist "$outName.tar.gz"
            & tar.exe -C (Split-Path -Parent $publishDir) -czf $result $outName
            if ($LASTEXITCODE -ne 0) { throw "tar.exe failed with exit code $LASTEXITCODE" }
            Write-Checksum $result
        }
        Write-Host "Note: archives made on Windows lose the executable flag. Run 'chmod +x $ExeName' after extracting."
    }
    "macos" {
        $container = Join-Path $Dist $outName
        $bundle = Join-Path $container "$AppName.app"
        # Only the app bundle is replaced. The client keeps its files in the folder DcAvalonia-files beside the bundle.
        if (Test-Path $bundle) { Remove-Item -Recurse -Force $bundle }
        New-Item -ItemType Directory -Force (Join-Path $bundle "Contents\MacOS"), (Join-Path $bundle "Contents\Resources") | Out-Null
        Copy-Item -Recurse (Join-Path $publishDir "*") (Join-Path $bundle "Contents\MacOS")
        (Get-Content (Join-Path $Root "packaging\macos\Info.plist") -Raw).Replace("@VERSION@", $Version) | Set-Content -NoNewline -Encoding utf8 (Join-Path $bundle "Contents\Info.plist")
        $result = $bundle
        if ($Format -eq "zip") {
            $result = Join-Path $Dist "$outName.zip"
            New-Zip $bundle $result $false
            Write-Checksum $result
        }
        Write-Host "Note: the app icon and the code signature are added only when building on a Mac."
        Write-Host "      Before starting an arm64 build on a Mac, run: chmod +x `"$AppName.app/Contents/MacOS/$ExeName`" and codesign --force --deep --sign - `"$AppName.app`""
    }
}

if ($Os -eq "windows" -and $Format -eq "folder") {
    Write-Host "Start the client with $(Join-Path $result "$ExeName.exe")"
}
Show-Result $result
