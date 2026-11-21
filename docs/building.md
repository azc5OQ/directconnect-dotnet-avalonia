# Building

The build scripts turn a fresh copy of the repository into a program you can start. They are meant for a computer with nothing installed: the script downloads the .NET SDK and every package into the project folder and builds from there. Visual Studio and Rider are not needed.

## Quick start

| System | Command | Default result |
|---|---|---|
| Windows 10 or 11 | double-click `build-windows.bat` | `dist\dcpp-avalonia-<version>-windows-<arch>\DcAvalonia.exe` |
| Linux | `sh build-linux.sh` | `dist/dcpp-avalonia-<version>-linux-<arch>.AppImage` |
| macOS | `sh build-mac.sh` | `dist/dcpp-avalonia-<version>-macos-<arch>.dmg` |
| Android, on any of the three | `build-android.bat` or `sh build-android.sh` | `dist/dcpp-avalonia-<version>-android-arm64.apk` |

The [Android](#android) section below covers the APK. The script for Windows, Linux and macOS asks three questions: the operating system the build is for, the architecture and the output format. Press Enter to accept the default, which is the system and architecture you are running on. When the .NET SDK is missing, the script asks once whether it may download it.

On Windows a double-clicked build opens Explorer at the result when it is done. The window stays open until you press a key, so you can read any error. Keys pressed while the build runs are discarded, so they do not close the window at the end.

On Windows the `.sh` scripts do not build. When `build-linux.sh`, `build-mac.sh` or `build-android.sh` is started in Git Bash, MSYS2 or Cygwin, for example by a double-click when Git for Windows is installed, it starts `build-windows.bat` or `build-android.bat` before asking anything. Without options the `.bat` script opens in a new window and asks its questions there. With options it runs in the same terminal and the options are passed on under their PowerShell names: `--os` as `-Os`, `--arch` as `-Arch`, `--format` as `-Format` and `--yes` as `-Yes`.

## Requirements

**Windows:** Windows 10 or 11 and an internet connection. Windows PowerShell and `tar.exe` are part of Windows. The path of the project folder has to stay under 100 characters, because Windows limits file paths to 260 characters and the .NET SDK uses up to 160 of them inside the folder. A folder such as `C:\Users\Name\Downloads\dcpp-avalonia` works. The script stops with an explanation when the path is too long.

**Linux and macOS:** an internet connection plus `curl` or `wget`, `tar`, `gzip` and `sha256sum` or `shasum`. Every common distribution and macOS have them. The scripts are plain POSIX `sh`, so dash, busybox ash, bash and zsh run them the same way. Alpine and other musl systems get the musl build of the SDK. Systems without the ICU library run the SDK in invariant mode, which does not change the built program.

**Disk space:** about 1 GB for the SDK and the packages in `.tools`, plus about 200 MB per build in `dist`.

## Formats

| Host | Builds for Windows | Builds for Linux | Builds for macOS |
|---|---|---|---|
| Windows (`build-windows.bat`) | folder, zip | folder, tar.gz | .app, zip |
| Linux (`build-linux.sh`) | folder, zip | AppImage, folder, tar.gz | .app, zip |
| macOS (`build-mac.sh`) | folder, zip | folder, tar.gz | dmg, .app, zip |

Architectures are amd64, arm64 and, for Windows only, i386. .NET has no 32-bit runtime for Linux or macOS.

An AppImage needs a Linux machine or WSL. A dmg, the macOS app icon and the code signature need a Mac. A macOS build made elsewhere has neither icon nor signature, and Apple silicon Macs only start signed programs. Sign such a build on the Mac once with:

```
codesign --force --deep --sign - "DC++ Avalonia.app"
```

Archives for Linux or macOS made on Windows lose the executable flag. Run `chmod +x DcAvalonia` after extracting them.

## Where the results go

Everything lands in `dist/` in the project folder. Git ignores this folder.

| Path | Content |
|---|---|
| `dist/dcpp-avalonia-<version>-<os>-<arch>/` | folder build, ready to start |
| `dist/dcpp-avalonia-<version>-<os>-<arch>/data` and `downloads` | settings and downloads of a client started from the folder build. A new build keeps both folders and replaces the program files around them. |
| `dist/dcpp-avalonia-<version>-<os>-<arch>.zip`, `.tar.gz`, `.AppImage`, `.dmg` | packaged builds |
| `dist/*.sha256` | SHA-256 checksum of each package, readable by `sha256sum -c` |
| `dist/dcpp-avalonia-<version>-macos-<arch>/DC++ Avalonia.app` | macOS app bundle |
| `dist/.publish/` | intermediate files: raw publish output, AppImage folder, dmg staging, icon set |

The builds are self-contained, so the target computer needs no .NET installation.

The client stores everything in its own folder and nothing in the user profile, see [Privacy and stored data](privacy.md). The zip and tar.gz archives are packed from `dist/.publish`, so they never contain the `data` and `downloads` folders.

## What is downloaded

All downloads go to `.tools/` in the project folder. Git ignores this folder, and deleting it removes everything the build downloaded.

| What | Source | Where | When |
|---|---|---|---|
| .NET 10 SDK | Microsoft (`builds.dotnet.microsoft.com`), latest 10.0 release | `.tools\dotnet` on Windows, `.tools/dotnet-<os>-<arch>` on Linux and macOS | when no .NET 10 SDK is installed |
| NuGet packages and the .NET runtime for the target system | nuget.org only, set in `nuget.config` | `.tools/nuget`, and the downloaded package files in `.tools/nuget-http-cache` | during every build, cached after the first |
| appimagetool | GitHub, AppImage project | `.tools/` | only for an AppImage, when it is not installed |

An installed .NET 10 SDK is used when there is one. On Linux and macOS the SDK archive is checked against the SHA-512 file Microsoft publishes next to it. On Windows Microsoft's `dotnet-install.ps1` downloads and unpacks the SDK. Package versions are fixed in `Directory.Packages.props`, and `global.json` keeps the build on a .NET 10 SDK.

The scripts turn off .NET telemetry, keep the SDK's first-run files in `.tools` and build without background compiler servers, so no process keeps running after the build.

## Unattended builds

The questions can be answered with parameters, and `--yes` or `-Yes` allows downloads without asking.

```
build-windows.bat -Os windows -Arch amd64 -Format zip -Yes
sh build-linux.sh --os linux --arch amd64 --format appimage --yes
sh build-mac.sh --os macos --arch arm64 --format dmg --yes
```

On Windows the test run may make Windows Firewall ask once whether the test program may use the network, since the tests run hubs on the local computer.

The GitHub workflow in `.github/workflows/build.yml` runs the tests and builds the Windows zips, the Linux AppImage and tar.gz and the macOS dmgs with these commands.

## Android

`build-android.bat` on Windows and `sh build-android.sh` on Linux and macOS build an APK. The result is the same on every host.

The APK is meant for **tablets**. It shows the same layout as the desktop version, with the sidebar, the pages and the Transfers panel side by side. Phones can run it too: Settings, Size makes the whole interface smaller, down to 50 percent.

The script asks one question, the devices the APK is for:

| Choice | Devices |
|---|---|
| arm64 | nearly every tablet and phone from 2017 on, the default |
| arm | older 32-bit tablets |
| x64 | emulators and Chromebooks |
| all | one larger APK for every device |

It downloads everything into `.tools`: about 3 GB the first time, which takes about 6 GB of disk space.

| What | Source | Where |
|---|---|---|
| .NET 10 SDK | Microsoft | `.tools\dotnet` on Windows, `.tools/dotnet-<os>-<arch>` on Linux and macOS |
| Android workload of .NET | Microsoft, through `dotnet workload install android` | inside the SDK folder |
| Java JDK (Microsoft Build of OpenJDK 21), checked against its SHA-256 file | Microsoft | `.tools\jdk`, or `.tools/jdk-<os>-<arch>` |
| Android SDK: platform, build tools and platform tools | Google, through the `InstallAndroidDependencies` target of .NET | `.tools/android-sdk` |

The Android build always uses the SDK in `.tools`, because a workload can only be added to an SDK folder the user may write to. A JDK named by `JAVA_HOME` is used instead of the download. Alpine and other musl systems need that, since Microsoft offers no JDK for them.

**License:** Google publishes the Android SDK under the [Android Software Development Kit License Agreement](https://developer.android.com/studio/terms). The script shows the link and asks whether you accept it, and you answer with `y`. `-Yes` or `--yes` accepts it without asking. The answer is remembered in `.tools/android-sdk`.

**Signing key:** Android only installs signed apps. The first build creates a key in `.tools/android-signing/dcavalonia.keystore`. Keep this file: an APK signed with another key cannot update the installed app, which then has to be uninstalled first. Three environment variables use your own key instead: `DCAVALONIA_ANDROID_KEYSTORE`, `DCAVALONIA_ANDROID_KEY_ALIAS` and `DCAVALONIA_ANDROID_PASS`.

**Result:** `dist/dcpp-avalonia-<version>-android-<choice>.apk` with its `.sha256` file. Copy it to the tablet and open it there. Android asks once to allow installs from the app that opens it, for example the file manager.

Unattended:

```
build-android.bat -Arch arm64 -Yes
sh build-android.sh --arch all --yes
```

On Android the client keeps its settings and its downloads in the private storage of the app, which other apps cannot read. Copy to… on the Downloads page copies chosen files to a folder the user picks. Settings, Transfers, can also point downloads to a folder inside Download or Documents, with a warning that other apps can read it. Android 11 and newer allow that without a permission, and Android 10 and older ask for the storage permission. Android lets apps read only their own folders and media, so sharing works for folders the app can reach as files. The folder picker may offer other folders that cannot be shared.

## Known limits

- Builds are not signed with a Windows code signing certificate, so Windows SmartScreen warns on the first start.
- macOS builds carry an ad-hoc signature without Apple notarization. A dmg downloaded from the internet needs a right click and Open on the first start, or `xattr -dr com.apple.quarantine "DC++ Avalonia.app"`.
- There is no installer for Windows and no deb or rpm package for Linux.
- The APK is signed with a key made on the build machine and is not published on Google Play.
- appimagetool comes from the moving `continuous` release of the AppImage project and is not checked against a checksum.
