# DC++ .NET Avalonia

DC++ .NET Avalonia is a Direct Connect client for Windows, macOS, Linux and Android. It connects to NMDC, NMDCS, ADC and ADCS hubs and lets you chat, search, browse other users' files, download and share. It is written in C# with .NET 10 and Avalonia 12, so one code base runs on all four systems.

The client is a new implementation based on the Direct Connect protocol documents, with a reworked interface.

![The main window with the public hub list](docs/images/explore-hubs.png)

## Features

- **Hubs.** NMDC (`dchub://` or `nmdc://`), NMDCS (`nmdcs://`), ADC (`adc://`) and ADCS (`adcs://`). NMDCS and ADCS encrypt the connection to the hub with TLS and support an optional certificate keyprint check. Hubs support password login, automatic reconnect and redirects. Nine public hub lists are merged into one searchable list. Favorite hubs keep their own nick, password and encoding, and recent hubs stay listed when they leave the public lists.
- **Chat.** Nick colors, mentions, Tab nick completion, `/me`, clickable magnet links and private messages. The NMDC text encoding is detected per hub, so Cyrillic hubs show readable text.
- **Search.** By name or TTH, with file type and size filters, active and passive. Results from several users are grouped by TTH.
- **File browser.** Another user's files open in an explorer with a folder tree, tabs, back and forward history, a clickable path, a filter and five view modes: Details, List, Small icons, Large icons and Tiles.
- **Transfers.** Downloads by TTH in blocks: each block is checked against the Tiger tree of the file when it arrives, a wrong block is fetched again, and one file can come from several users at the same time. Downloads resume after a restart. Connections between clients are encrypted with TLS when the other client supports it, and file data is compressed with zlib when it shrinks. Whole folders keep their structure, uploads use slots, and small files get a free slot.
- **Sharing.** TTH hashing on all processor cores with a hash cache. Nothing is shared until you add a folder and confirm it, and private folders get a warning.
- **Uploads page.** Upload and download speed of the last ten minutes, and an optional upload history of who downloaded what. The history is off by default and can be deleted with one button.
- **Country flags.** An optional flag at the right edge of each user row shows the country of the user's IP address. The lookup runs offline on your device with a built-in GeoLite2 database, and you can load a newer `.mmdb` file.
- **Access control.** Block users from your files in the user list, the upload history or a running upload, by nick or CID and optionally by IP address. A second mode lets only the users you allow browse and download.
- **Secure delete.** Downloaded files are overwritten with random data one to three times before they are deleted, one file at a time or the whole download folder at once.
- **Interface.** Five color themes, three control styles (Fluent, SukiUI and Aero), accent color, compact mode, interface and chat fonts, an interface size from 50 to 200 percent, a rearrangeable layout and a see-through log window.
- **Android.** Tablets use the desktop layout. Phones show it smaller through the interface size. Downloads stay in the private storage of the app and Copy to moves them out on request.
- **Identity.** The client announces itself as `DC++` with its own version, on NMDC in the tag and on ADC in the user info. Settings, Client tag, sends another client name and version instead. Any text can follow your description.
- **Storage.** The client keeps settings, lists and downloads in its own folder, in `data` and `downloads`. It writes nothing to the user profile, so deleting the program folder removes it completely.

| File browser | Upload history |
|---|---|
| ![File browser in large icons view](docs/images/file-list-large-icons.png) | ![Uploads page](docs/images/uploads.png) |

## Getting started

Download or clone this repository and run the build script for your system. It downloads everything the build needs into the project folder, so you install nothing yourself, and Visual Studio or Rider is not needed.

| System | Run | Result |
|---|---|---|
| Windows 10 or 11 | double-click `build-windows.bat` | a folder with `DcAvalonia.exe` in `dist\` |
| Linux | `sh build-linux.sh` | an AppImage in `dist/` |
| macOS | `sh build-mac.sh` | a dmg in `dist/` |
| Android, built on any of the three | `build-android.bat` on Windows, `sh build-android.sh` on Linux and macOS | an APK for tablets in `dist/` |

Press Enter at each question to accept the default. The first build downloads about 250 MB and takes a few minutes. The Android build downloads about 3 GB the first time and needs about 6 GB of disk space, because it also needs the Android workload of .NET, a Java JDK and the Android SDK.

## Documentation

- [User guide](docs/user-guide.md) covers hubs, chat, search, the file browser, downloads, sharing, the Uploads page, settings and keyboard shortcuts.
- [Building](docs/building.md) explains the build scripts, their options, the downloads they need, the output formats and where the results go.
- [Privacy and stored data](docs/privacy.md) lists what other users see, what the client stores on your computer and how to delete it.
- [Compatibility](docs/compatibility.md) lists the other clients this client was tested with, what works with each of them and what was not tested.
- [Development](docs/development.md) describes the project layout and running the client from source.

## License

The project is intended to be released under the GNU General Public License, version 2 or later, the same license as DC++.

It uses these works of others:

| Work | License | Where |
|---|---|---|
| [Avalonia](https://avaloniaui.net) and the Avalonia DataGrid | MIT | NuGet packages |
| [SukiUI](https://github.com/kikipoulet/SukiUI) | MIT | NuGet package |
| [Aero theme for Avalonia](https://github.com/Splitwirez/avalonia-aero-theme) by Splitwirez | MIT | copied and ported to Avalonia 12 in `src/DcAvalonia.App/Themes/Aero`, with its license |
| CommunityToolkit.Mvvm, Microsoft.Data.Sqlite | MIT | NuGet packages |
| BouncyCastle | MIT | NuGet package |
| SharpZipLib | MIT | NuGet package |
| Inter font | SIL Open Font License | NuGet package |
| [Svg.Skia](https://github.com/wieslawsoltes/Svg.Skia) | MIT | NuGet package |
| [country-flag-icons](https://gitlab.com/catamphetamine/country-flag-icons) by catamphetamine | MIT | 3:2 flags in `src/DcAvalonia.App/Assets/Flags`, with their license |
| [GeoLite2 Country](https://www.maxmind.com) by MaxMind | [GeoLite End User License Agreement](https://www.maxmind.com/en/geolite2/eula) | `src/DcAvalonia.App/Assets/GeoIP`. This product includes GeoLite2 data created by MaxMind, available from https://www.maxmind.com. |
