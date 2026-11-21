# Builds the Android version of DC++ Avalonia as an APK without an IDE.
# build-android.bat in the repository root starts this script. Everything it needs is downloaded into .tools:
# the .NET SDK with its Android workload, a Java JDK and the Android SDK. Visual Studio and Android Studio are not needed.
# The APK is meant for tablets. It shows the same layout as the desktop version, and phones show it smaller through the interface size.
# Run it without parameters for questions, or pass -Arch and -Yes for unattended builds. -Yes also accepts the Android SDK license.
param(
    [ValidateSet("", "arm64", "arm", "x64", "all")] [string] $Arch = "",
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

$JdkFolder = Join-Path $Tools "jdk"
$AndroidSdkFolder = Join-Path $Tools "android-sdk"
$LicenseMarker = Join-Path $AndroidSdkFolder ".license-accepted"
$KeyStore = Join-Path $Tools "android-signing\dcavalonia.keystore"
$KeyAlias = "dcavalonia"
if ($env:DCAVALONIA_ANDROID_KEYSTORE) { $KeyStore = $env:DCAVALONIA_ANDROID_KEYSTORE }
if ($env:DCAVALONIA_ANDROID_KEY_ALIAS) { $KeyAlias = $env:DCAVALONIA_ANDROID_KEY_ALIAS }
# The password reaches keytool and the build through the environment, so it does not show in the process list.
if (-not $env:DCAVALONIA_ANDROID_PASS) { $env:DCAVALONIA_ANDROID_PASS = "dcavalonia" }

Write-Host ""
Write-Host "This builds the Android app of $AppName $Version. It is meant for tablets and shows the same layout as the desktop version."
Write-Host "Phones can run it too: make the interface smaller in Local client settings, Size."

# 1. Devices. Nearly every tablet since 2017 uses arm64, emulators and Chromebooks use x64.
$archOptions = @("arm64", "arm", "x64", "all")
if ($Arch -eq "") {
    Write-Host ""
    Write-Host "  arm64  nearly every tablet and phone from 2017 on"
    Write-Host "  arm    older 32-bit tablets"
    Write-Host "  x64    emulators and Chromebooks"
    Write-Host "  all    one larger APK for every device"
    $Arch = Select-Option "Which Android devices is the APK for?" "arm64" $archOptions
}
$rids = @{ arm64 = "android-arm64"; arm = "android-arm"; x64 = "android-x64"; all = "android-arm64,android-arm,android-x64" }[$Arch]

# 2. .NET SDK with the Android workload. Workloads can only be added to an SDK the user may write to, so the SDK in .tools is used.
$dotnet = Get-Dotnet $true
# The pack of the Android build tools shows whether the workload is in this SDK folder.
# dotnet workload list also names workloads Visual Studio installed into the system .NET, which this SDK cannot use.
$hasAndroid = Test-Path (Join-Path $LocalDotnetFolder "packs\Microsoft.Android.Sdk.Windows")
if (-not $hasAndroid) {
    Write-Host ""
    Write-Host "The Android workload of .NET is missing. It is downloaded into $LocalDotnetFolder (about 1.5 GB to download, 3.5 GB on disk)."
    if (-not (Confirm-Step "Download the Android workload now?")) { throw "The APK cannot be built without the Android workload." }
    & $dotnet workload install android
    if ($LASTEXITCODE -ne 0) { throw "Installing the Android workload failed with exit code $LASTEXITCODE" }
}

# 3. Java JDK. A JDK named by JAVA_HOME is used, otherwise the Microsoft Build of OpenJDK 21 is downloaded into .tools\jdk.
if ($env:JAVA_HOME -and (Test-Path (Join-Path $env:JAVA_HOME "bin\keytool.exe"))) { $JdkFolder = $env:JAVA_HOME }
$keytool = Join-Path $JdkFolder "bin\keytool.exe"
if (-not (Test-Path $keytool)) {
    $jdkArch = "x64"
    if ($env:PROCESSOR_ARCHITECTURE -eq "ARM64") { $jdkArch = "aarch64" }
    $jdkUrl = "https://aka.ms/download-jdk/microsoft-jdk-21-windows-$jdkArch.zip"
    Write-Host ""
    Write-Host "The Android build needs a Java JDK. The Microsoft Build of OpenJDK 21 can be downloaded into $JdkFolder (about 200 MB)."
    if (-not (Confirm-Step "Download the JDK now?")) { throw "The APK cannot be built without a Java JDK." }
    New-Item -ItemType Directory -Force $Tools | Out-Null
    $archive = Join-Path $Tools "jdk.zip"
    Write-Host "Downloading $jdkUrl"
    Invoke-WebRequest -Uri $jdkUrl -OutFile $archive -UseBasicParsing
    # Microsoft publishes a SHA-256 file next to every JDK archive, so a broken or altered download is caught before it runs.
    # The file is saved first, since Windows PowerShell hands out the content of a .txt download as bytes.
    $checksumFile = Join-Path $Tools "jdk.zip.sha256"
    Invoke-WebRequest -Uri "$jdkUrl.sha256sum.txt" -OutFile $checksumFile -UseBasicParsing
    $expected = ((Get-Content -Raw $checksumFile).Trim() -split '\s+')[0].ToLowerInvariant()
    Remove-Item -Force $checksumFile
    $actual = (Get-FileHash -Algorithm SHA256 $archive).Hash.ToLowerInvariant()
    if ($expected -ne $actual) {
        Remove-Item -Force $archive
        throw "The JDK download does not match its SHA-256 checksum. Run the script again."
    }
    $unpack = Join-Path $Tools "jdk-unpack"
    if (Test-Path $unpack) { Remove-Item -Recurse -Force $unpack }
    New-Item -ItemType Directory -Force $unpack | Out-Null
    & tar.exe -xf $archive -C $unpack
    if ($LASTEXITCODE -ne 0) { throw "Unpacking the JDK failed with exit code $LASTEXITCODE" }
    $inner = Get-ChildItem $unpack -Directory | Select-Object -First 1
    if (Test-Path $JdkFolder) { Remove-Item -Recurse -Force $JdkFolder }
    Move-Item $inner.FullName $JdkFolder
    Remove-Item -Recurse -Force $unpack
    Remove-Item -Force $archive
    $keytool = Join-Path $JdkFolder "bin\keytool.exe"
}

# 4. Android SDK. Google publishes it under its own license, which the user accepts once.
$androidProperties = @("-p:EnableAndroid=true", "-p:AndroidSdkDirectory=$AndroidSdkFolder", "-p:JavaSdkDirectory=$JdkFolder")
if (-not (Test-Path $LicenseMarker)) {
    Write-Host ""
    Write-Host "The Android SDK is published by Google under the Android Software Development Kit License Agreement:"
    Write-Host "  https://developer.android.com/studio/terms"
    Write-Host "The build needs it. It is downloaded into $AndroidSdkFolder (about 1 GB)."
    $accepted = [bool] $Yes
    if (-not $Yes) {
        $answer = Read-Host "Do you accept this license and want to download the Android SDK now? [y/N]"
        $accepted = $answer -match '^(y|yes)$'
    }
    if (-not $accepted) { throw "The APK cannot be built without the Android SDK, so the build stops here." }
}
Write-Host ""
Write-Host "Checking the Android SDK in $AndroidSdkFolder"
& $dotnet build $AppProject -t:InstallAndroidDependencies -f net10.0-android @androidProperties -p:AcceptAndroidSdkLicenses=True --disable-build-servers -v:minimal
if ($LASTEXITCODE -ne 0) { throw "Installing the Android SDK failed with exit code $LASTEXITCODE" }
New-Item -ItemType File -Force $LicenseMarker | Out-Null

# 5. Signing key. Android only installs signed apps, and an update must carry the same key as the installed app.
if (-not (Test-Path $KeyStore)) {
    Write-Host ""
    Write-Host "Creating the signing key $KeyStore. Keep it: an app built with another key cannot update the installed one."
    New-Item -ItemType Directory -Force (Split-Path -Parent $KeyStore) | Out-Null
    & $keytool -genkeypair -noprompt -keystore $KeyStore -alias $KeyAlias -keyalg RSA -keysize 2048 -validity 10000 -storepass:env DCAVALONIA_ANDROID_PASS -keypass:env DCAVALONIA_ANDROID_PASS -dname "CN=DcAvalonia local build"
    if ($LASTEXITCODE -ne 0) { throw "Creating the signing key failed with exit code $LASTEXITCODE" }
}

# 6. APK
$outName = "dcpp-avalonia-$Version-android-$Arch"
$publishDir = Join-Path $Dist ".publish\$outName"
Write-Host ""
Write-Host "Building $AppName $Version for Android ($rids)"
if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
New-Item -ItemType Directory -Force $Dist | Out-Null
# The devices go in a property of the app project only. RuntimeIdentifiers on the command line would reach the core project too.
& $dotnet publish $AppProject -c Release -f net10.0-android @androidProperties "-p:DcAndroidAbis=$rids" `
    -p:AndroidKeyStore=true "-p:AndroidSigningKeyStore=$KeyStore" "-p:AndroidSigningKeyAlias=$KeyAlias" `
    "-p:AndroidSigningKeyPass=env:DCAVALONIA_ANDROID_PASS" "-p:AndroidSigningStorePass=env:DCAVALONIA_ANDROID_PASS" `
    --disable-build-servers -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
$apk = Get-ChildItem $publishDir -Filter "*-Signed.apk" | Select-Object -First 1
if (-not $apk) { throw "The build finished without a signed APK in $publishDir." }
$result = Join-Path $Dist "$outName.apk"
Copy-Item -Force $apk.FullName $result
Write-Checksum $result

Write-Host ""
Write-Host "Copy the APK to the tablet and open it there. Android asks once to allow installs from the app that opens it."
Show-Result $result
