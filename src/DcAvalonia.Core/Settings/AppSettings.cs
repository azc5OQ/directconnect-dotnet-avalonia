namespace DcAvalonia.Core.Settings;

/// <summary>
/// Class that holds all user settings. It is stored as settings.json in the data directory.
/// </summary>
public class AppSettings
{
    /// <summary>
    /// Default order of the main areas.
    /// </summary>
    public const String DefaultMainLayout = "Navigation,Pages,Transfers";

    /// <summary>
    /// Method that returns the hub list addresses DC++ uses by default.
    /// </summary>
    public static List<String> GetDefaultHubListUrls()
    {
        return
        [
            "https://www.te-home.net/?do=hublist&get=hublist.xml.bz2",
            "https://dchublist.org/hublist.xml.bz2",
            "https://dcnf.github.io/Hublist/hublist.xml.bz2",
            "https://dchublists.com/?do=hublist&get=hublist.xml.bz2",
            "https://dchublist.biz/?do=hublist&get=hublist.xml.bz2",
            "https://www.dchublist.ru/hublist.xml.bz2",
            "https://hublist.eu/hublist.xml.bz2",
            "http://www.hublist.org/PublicHubList.xml.bz2",
            "http://www.dchub.net/hublist.xml.bz2",
        ];
    }

    /// <summary>
    /// Version of the settings format, used to migrate old values.
    /// </summary>
    public Int32 Version { get; set; }

    /// <summary>
    /// Nick used on hubs that have no nick of their own in the favorites.
    /// </summary>
    public String Nick { get; set; } = String.Empty;

    /// <summary>
    /// Description shown to other users.
    /// </summary>
    public String Description { get; set; } = String.Empty;

    /// <summary>
    /// E-mail shown to other users.
    /// </summary>
    public String Email { get; set; } = String.Empty;

    /// <summary>
    /// Client tag style: "Standard" sends name, version, mode, hub counts and slots, "Minimal" sends name and version.
    /// </summary>
    public String TagStyle { get; set; } = "Standard";

    /// <summary>
    /// Client name sent to hubs and other clients instead of "DC++ Avalonia", for example "++" as DC++ sends it. Empty sends the own name.
    /// Some hubs only pass searches and connection requests for the client names they know.
    /// </summary>
    public String CustomClientName { get; set; } = String.Empty;

    /// <summary>
    /// Client version sent together with CustomClientName, for example "0.868". Empty sends the own version.
    /// </summary>
    public String CustomClientVersion { get; set; } = String.Empty;

    /// <summary>
    /// Text added after the description other users see, for example a link. Empty adds nothing.
    /// </summary>
    public String DescriptionSuffix { get; set; } = String.Empty;

    /// <summary>
    /// Connection mode reported to hubs.
    /// </summary>
    public ConnectionMode ConnectionMode { get; set; } = ConnectionMode.Automatic;

    /// <summary>
    /// TCP port for incoming peer connections in active mode.
    /// </summary>
    public Int32 TcpPort { get; set; }

    /// <summary>
    /// UDP port for incoming search results in active mode.
    /// </summary>
    public Int32 UdpPort { get; set; }

    /// <summary>
    /// External IP address to report in active mode. Empty means the address the hub reports.
    /// </summary>
    public String ExternalIp { get; set; } = String.Empty;

    /// <summary>
    /// Folder where finished downloads are stored.
    /// </summary>
    public String DownloadDirectory { get; set; } = String.Empty;

    /// <summary>
    /// Number of upload slots.
    /// </summary>
    public Int32 UploadSlots { get; set; } = 3;

    /// <summary>
    /// Number of downloads that may run at the same time.
    /// </summary>
    public Int32 MaxDownloads { get; set; } = 5;

    /// <summary>
    /// Number of users one file is downloaded from at the same time. One turns this off, so a file comes from one user at a time.
    /// </summary>
    public Int32 SourcesPerFile { get; set; } = 3;

    /// <summary>
    /// Whether file data is compressed with zlib during transfers when the other client supports it. Files in compressed formats are sent as they are.
    /// </summary>
    public bool CompressTransfers { get; set; } = true;

    /// <summary>
    /// Whether the client tries a direct connection when it and the other user are both in passive mode (NAT traversal).
    /// On ADC hubs this makes the hub tell other users the own address also in passive mode.
    /// </summary>
    public bool AllowNatTraversal { get; set; } = true;

    /// <summary>
    /// Whether the client in passive mode answers searches of passive users who announce NAT traversal. The results go through the
    /// hub, and a download that follows needs NAT traversal, so AllowNatTraversal must be on too. Without this, two passive users
    /// never see each other's files in search results.
    /// </summary>
    public bool AnswerPassiveSearchesWithNatTraversal { get; set; } = true;

    /// <summary>
    /// Most results sent for one search of a user in active mode. They go to that user directly over UDP.
    /// </summary>
    public Int32 SearchResultsForActiveUsers { get; set; } = 10;

    /// <summary>
    /// Most results sent for one search of a user in passive mode. They go through the hub, which passes them on to that user.
    /// </summary>
    public Int32 SearchResultsForPassiveUsers { get; set; } = 5;

    /// <summary>
    /// Whether hubs may send groups of lines, such as the user list, compressed with zlib (ZPipe on NMDC hubs, ZLIF on ADC hubs).
    /// </summary>
    public bool AllowHubCompression { get; set; } = true;

    /// <summary>
    /// Whether an ADC hub that asks for it gets a bloom filter over the hashes of the shared files. With it the hub passes a search
    /// for a file hash on only to clients that can have the file. It also lets the hub test whether this client shares a file with a given hash.
    /// </summary>
    public bool SendBloomFilter { get; set; } = true;

    /// <summary>
    /// Whether hubs may define their own menu entries, which send a text written by the hub to the hub.
    /// </summary>
    public bool AllowHubUserCommands { get; set; } = true;

    /// <summary>
    /// Whether the client opens hub addresses and magnet links given on the command line, handed over by a second start,
    /// pasted or dropped on the window.
    /// </summary>
    public bool AcceptLinks { get; set; } = true;

    /// <summary>
    /// Whether private messages with users on ADC hubs go over a direct encrypted connection when both clients support it
    /// (the ADC extension CCPM). The hub then does not see them. Needs EncryptPeerConnections.
    /// </summary>
    public bool AllowPeerChat { get; set; } = true;

    /// <summary>
    /// Whether the checked blocks of files of at least 20 MiB that are still downloading are offered to other users who search
    /// for the file by TTH (partial file sharing, the ADC command PSR).
    /// </summary>
    public bool SharePartialFiles { get; set; } = true;

    /// <summary>
    /// Whether the client takes part in the DHT, the network of StrongDC++ and its successors that finds sources of files without a hub.
    /// </summary>
    public bool UseDht { get; set; }

    /// <summary>
    /// UDP port of the DHT.
    /// </summary>
    public Int32 DhtPort { get; set; } = Dht.DhtOptions.DefaultPort;

    /// <summary>
    /// Address of a list of DHT nodes, asked when no node is known. Empty by default, since the lists StrongDC++ and FlylinkDC++ used
    /// do not answer any more.
    /// </summary>
    public String DhtBootstrapUrl { get; set; } = String.Empty;

    /// <summary>
    /// DHT nodes given by hand as "address:port", contacted at each start of the DHT.
    /// </summary>
    public List<String> DhtNodes { get; set; } = [];

    /// <summary>
    /// Random key in base32 from which the client makes a UDP key for each address it talks to in the DHT. Created at the first start.
    /// </summary>
    public String DhtKey { get; set; } = String.Empty;

    /// <summary>
    /// Whether connections with other clients are encrypted with TLS when the other client supports it.
    /// Many users only accept encrypted connections.
    /// </summary>
    public bool EncryptPeerConnections { get; set; } = true;

    /// <summary>
    /// Whether uploads are recorded in the upload history. Off by default, since the history holds nicks and IP addresses of other users.
    /// </summary>
    public bool KeepUploadHistory { get; set; }

    /// <summary>
    /// Number of random overwrites, from 1 to 3, before a downloaded file is deleted. The delete dialog starts with this number.
    /// </summary>
    public Int32 WipePasses { get; set; } = 1;

    /// <summary>
    /// Number of days upload history entries are kept. Zero keeps them until the history is cleared.
    /// </summary>
    public Int32 UploadHistoryDays { get; set; } = 30;

    /// <summary>
    /// Text encoding for NMDC hubs that have no encoding of their own in the favorites. "auto" detects it per hub.
    /// </summary>
    public String NmdcEncoding { get; set; } = "auto";

    /// <summary>
    /// Name of the selected UI theme.
    /// </summary>
    public String Theme { get; set; } = "Dark";

    /// <summary>
    /// Control style: Fluent, SukiUI or Aero. It takes effect at the next start.
    /// </summary>
    public String ControlStyle { get; set; } = "Fluent";

    /// <summary>
    /// Accent color as #RRGGBB. Empty means the accent of the theme.
    /// </summary>
    public String AccentColor { get; set; } = String.Empty;

    /// <summary>
    /// List density, "Comfortable" or "Compact".
    /// </summary>
    public String Density { get; set; } = "Comfortable";

    /// <summary>
    /// Scale of the whole interface, from 0.5 to 2.
    /// </summary>
    public Double UiScale { get; set; } = 1;

    /// <summary>
    /// Font size of the chat text.
    /// </summary>
    public Double ChatFontSize { get; set; } = 13;

    /// <summary>
    /// Font family of the user interface. Empty means the built-in Inter font.
    /// </summary>
    public String UiFont { get; set; } = String.Empty;

    /// <summary>
    /// Font family of the chat text. Empty means the user interface font.
    /// </summary>
    public String ChatFont { get; set; } = String.Empty;

    /// <summary>
    /// Whether join and part messages are shown in hub chat.
    /// </summary>
    public bool ShowJoinsAndParts { get; set; }

    /// <summary>
    /// Whether a country flag is shown to the right of nicks in the user list.
    /// </summary>
    public bool ShowCountryFlags { get; set; } = true;

    /// <summary>
    /// Whether only users on the allowed list may browse and download. Otherwise everyone may, except blocked users.
    /// </summary>
    public bool AllowedUsersOnly { get; set; }

    /// <summary>
    /// Whether connecting, login and disconnect lines are shown in hub chat.
    /// </summary>
    public bool ChatShowConnectionStatus { get; set; } = true;

    /// <summary>
    /// Whether messages from the hub itself are shown in hub chat.
    /// </summary>
    public bool ChatShowHubMessages { get; set; } = true;

    /// <summary>
    /// Whether text encoding notices are shown in hub chat.
    /// </summary>
    public bool ChatShowEncodingNotices { get; set; } = true;

    /// <summary>
    /// Minimum log level: Debug, Info, Warning or Error.
    /// </summary>
    public String LogLevel { get; set; } = "Info";

    /// <summary>
    /// Whether the log is written to dcavalonia.log in the data directory.
    /// </summary>
    public bool WriteLogFile { get; set; } = true;

    /// <summary>
    /// Whether hub events are logged.
    /// </summary>
    public bool LogHubs { get; set; } = true;

    /// <summary>
    /// Whether main chat and private messages are logged.
    /// </summary>
    public bool LogChat { get; set; }

    /// <summary>
    /// Whether every protocol line is logged. It needs the Debug level.
    /// </summary>
    public bool LogProtocol { get; set; }

    /// <summary>
    /// Whether peer connections are logged.
    /// </summary>
    public bool LogPeers { get; set; } = true;

    /// <summary>
    /// Whether searches are logged.
    /// </summary>
    public bool LogSearches { get; set; } = true;

    /// <summary>
    /// Whether share scanning and hashing are logged.
    /// </summary>
    public bool LogShare { get; set; } = true;

    /// <summary>
    /// Whether downloads and uploads are logged.
    /// </summary>
    public bool LogTransfers { get; set; } = true;

    /// <summary>
    /// Background opacity of the log window from 0.3 to 1.
    /// </summary>
    public Double LogWindowOpacity { get; set; } = 0.85;

    /// <summary>
    /// Whether the log window stays above other windows.
    /// </summary>
    public bool LogWindowTopmost { get; set; } = true;

    /// <summary>
    /// Whether the transfers panel at the bottom of the main window is open.
    /// </summary>
    public bool TransfersPanelOpen { get; set; } = true;

    /// <summary>
    /// Order of the main areas in the left, top and bottom slots, for example "Navigation,Pages,Transfers".
    /// </summary>
    public String MainLayout { get; set; } = AppSettings.DefaultMainLayout;

    /// <summary>
    /// Width of the left slot in pixels.
    /// </summary>
    public Double SidebarWidth { get; set; } = 248;

    /// <summary>
    /// Height of the bottom slot in pixels.
    /// </summary>
    public Double BottomPanelHeight { get; set; } = 180;

    /// <summary>
    /// Whether the user list is on the left of the hub chat.
    /// </summary>
    public bool HubUsersOnLeft { get; set; }

    /// <summary>
    /// Whether the folder tree is on the right of the file table in file lists.
    /// </summary>
    public bool FileListTreeOnRight { get; set; }

    /// <summary>
    /// View mode that new file list tabs open in: Details, List, SmallIcons, LargeIcons or Tiles.
    /// </summary>
    public String FileListViewMode { get; set; } = "Details";

    /// <summary>
    /// Size of the icons in file lists, in percent of the normal size, from 50 to 250. The slider in the bar of a file list sets it.
    /// </summary>
    public Int32 FileListIconSize { get; set; } = 100;

    /// <summary>
    /// Left edge of the main window in pixels.
    /// </summary>
    public Double WindowX { get; set; }

    /// <summary>
    /// Top edge of the main window in pixels.
    /// </summary>
    public Double WindowY { get; set; }

    /// <summary>
    /// Width of the main window. Zero means the default size.
    /// </summary>
    public Double WindowWidth { get; set; }

    /// <summary>
    /// Height of the main window. Zero means the default size.
    /// </summary>
    public Double WindowHeight { get; set; }

    /// <summary>
    /// Whether the main window was maximized.
    /// </summary>
    public bool WindowMaximized { get; set; }

    /// <summary>
    /// Hubs the user logged in to, newest first.
    /// </summary>
    public List<RecentHub> RecentHubs { get; set; } = [];

    /// <summary>
    /// Local folders in the share.
    /// </summary>
    public List<SharedFolder> SharedFolders { get; set; } = [];

    /// <summary>
    /// Addresses of public hub lists.
    /// </summary>
    public List<String> HubListUrls { get; set; } = AppSettings.GetDefaultHubListUrls();

    /// <summary>
    /// Private ID in base32. The CID that other users see is the Tiger hash of this value.
    /// </summary>
    public String Pid { get; set; } = String.Empty;
}
