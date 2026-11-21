# Development

## Running from source

With a .NET 10 SDK installed:

```
dotnet build DcAvalonia.slnx
dotnet run --project src/DcAvalonia.App
```

Without an installed SDK, run a build script once. It downloads the SDK into `.tools`, and `.tools/dotnet/dotnet` (`.tools\dotnet\dotnet.exe` on Windows) then runs the same commands.

The environment variable `DCAVALONIA_DATA_DIR` starts the client with another data folder. Use it for a second instance next to your normal one, for example to test transfers between two clients on one computer.

## Project layout

| Path | Content |
|---|---|
| `src/DcAvalonia.Core` | protocols, hashing, share, search, transfers, settings and the upload history. It has no UI code. |
| `src/DcAvalonia.App` | the Avalonia interface: view models, views, themes and services. `Platforms/Android` holds the Android entry point, manifest and icons. |
| `build/`, `build-*.sh`, `build-windows.bat` | build scripts, see [Building](building.md) |
| `packaging/` | icons, the Linux desktop file and AppRun, the macOS Info.plist |
| `docs/` | this documentation |

Package versions are kept in `Directory.Packages.props`, shared project settings and the version number in `Directory.Build.props`, and `global.json` keeps the build on a .NET 10 SDK. `nuget.config` limits package sources to nuget.org.

### Core

- `DcClient` creates and connects all managers. The app talks to the core through it.
- `Hubs/Nmdc` and `Hubs/Adc` implement the two hub protocols behind `IHub`. `NmdcTextCodec` detects the text encoding of NMDC hubs.
- `Hashing` computes Tiger tree hashes and stores them in SQLite.
- `Share` scans shared folders and builds and parses `files.xml.bz2` file lists.
- `Search` sends searches and answers incoming ones from the share.
- `Transfers` holds peer connections for both protocols, the download queue, uploads with slots, the transfer tracker with the speed history and the upload history.
- `Settings` holds `AppSettings`, favorites and the JSON file helper with a backup copy.

### App

- `ViewModels` holds one view model per page. `MainWindowViewModel` owns the pages and the sidebar.
- `Views` holds the matching views with compiled bindings. `ViewLocator` maps view models to views.
- `Services` holds the theme service, the dispatcher helper, file pickers and the layout service.
- `Themes` holds the shared control styles and the icons. `Themes/Aero` is the Aero theme by Splitwirez, copied with its MIT license and ported to Avalonia 12. Its `README.md` lists the changes, and it is left in its original code style.
- `ControlStyleService` swaps the Fluent theme for SukiUI or Aero at start, before the first window opens. `ThemeService` applies the colors on top.

## Android

`src/DcAvalonia.App` also targets `net10.0-android`, but only when the property `EnableAndroid` is `true`. Desktop builds, the tests and an IDE without the Android workload never see the Android target.

```
dotnet build src/DcAvalonia.App -f net10.0-android -p:EnableAndroid=true
```

This needs an SDK with the Android workload, a JDK and the Android SDK. `build-android.bat` and `build-android.sh` set all three up in `.tools`, and their paths can then be passed with `-p:AndroidSdkDirectory` and `-p:JavaSdkDirectory`.

On Android the app runs in one view instead of a window. `App` creates `MainView` directly, which the desktop `MainWindow` also hosts, and the log opens as a panel inside the view. `AndroidApp` sets the download folder before the interface starts, and `MainActivity` saves settings and the queue when the app goes to the background.

## Data folders

| How the client was started | Data folder | Default download folder |
|---|---|---|
| from a folder build on Windows, Linux or macOS | `data` in the program folder | `downloads` in the program folder |
| from a Linux AppImage | `DcAvalonia-files/data` beside the `.AppImage` file | `DcAvalonia-files/downloads` beside it |
| from a macOS app bundle | `DcAvalonia-files/data` beside `DC++ Avalonia.app` | `DcAvalonia-files/downloads` beside it |
| on Android | the private storage of the app, removed with the app | the private storage of the app |

A client started with `dotnet run` uses `data` and `downloads` in its output folder, for example `src/DcAvalonia.App/bin/Debug/net10.0/`. `AppPaths` in `DcAvalonia.Core/Common` resolves the folders.

[Privacy and stored data](privacy.md) lists the files in it.
