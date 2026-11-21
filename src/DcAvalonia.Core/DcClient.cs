using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using DcAvalonia.Core.Chat;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Dht;
using DcAvalonia.Core.Hashing;
using DcAvalonia.Core.HubList;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Nmdc;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.Core;

/// <summary>
/// Class that creates and connects all parts of the client: settings, hashing, share, hubs, search and transfers.
/// The UI talks to the core through this class.
/// </summary>
public sealed class DcClient : IClientContext, IAsyncDisposable
{
    /// <summary>
    /// Client name other users see in ADC user info and in file lists, so they can look the client up.
    /// </summary>
    public const String ApplicationName = "DC++ Avalonia";

    /// <summary>
    /// Name of the program without spaces, used in the User-Agent of hub list downloads.
    /// </summary>
    public const String ApplicationTag = "DC++Avalonia";

    /// <summary>
    /// Client name sent to hubs and other clients unless the settings name another one: in the NMDC $MyINFO tag,
    /// in the lock Pk value and in the ADC user info. It has no space, since a space ends the name in the NMDC tag.
    /// </summary>
    public const String DefaultClientName = "DC++";

    /// <summary>
    /// Client version sent to hubs and peers.
    /// </summary>
    public const String ApplicationVersion = "0.1.0";

    /// <summary>
    /// Constructor that loads the settings and creates the managers. Nothing connects until StartAsync.
    /// </summary>
    public DcClient(String dataDirectory)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        this.DataDirectory = dataDirectory;
        Directory.CreateDirectory(dataDirectory);
        this._settingsPath = Path.Combine(dataDirectory, "settings.json");
        this.Settings = JsonFile.Load<AppSettings>(this._settingsPath);
        this.ApplyDefaults();
        this.ApplyLogSettings();
        this.HashStore = new HashStore(dataDirectory);
        this.Hashing = new HashManager(this.HashStore);
        this.Share = new ShareManager(this.HashStore, this.Hashing, this.Cid, $"{ApplicationName} {ApplicationVersion}");
        this.Listener = new Listener();
        this.Hubs = new HubManager(this);
        this.Search = new SearchManager(this.Hubs, this.Share, this.Listener, () => this.Settings);
        this.Queue = new DownloadQueue(dataDirectory);
        this.Transfers = new TransferTracker();
        String fileListDirectory = Path.Combine(dataDirectory, "filelists");
        this.Downloads = new DownloadManager(this.Queue, this.Hubs, fileListDirectory, () => this.Settings.DownloadDirectory, () => this.Settings.MaxDownloads, () => this.Settings.WipePasses, () => this.Settings.SourcesPerFile, () => this.Settings.CompressTransfers, this.HashStore, () => this.Settings.SharePartialFiles);
        this.FileListDirectory = fileListDirectory;
        this.UploadHistory = new UploadHistory(dataDirectory, () => this.Settings.KeepUploadHistory);
        this.Access = new AccessList(dataDirectory);
        this.Uploads = new UploadManager(this.Share, this.HashStore, this.UploadHistory, this.Access, () => this.Settings.UploadSlots, () => this.Settings.AllowedUsersOnly)
        {
            PartialFiles = this.Downloads,
        };
        this.PartialSharing = new PartialSharing(this.Hubs, this.Share, this.Listener, this.Downloads, () => this.Settings.SharePartialFiles);
        this.Dht = new DhtNetwork(this, dataDirectory, new DhtOptions())
        {
            GetPublishedFiles = this.GetDhtPublishedFiles,
            GetWantedFiles = this.Downloads.GetFilesWithoutOnlineSource,
            GetSharedParts = this.Downloads.GetSharedParts,
        };
        this.Dht.SourceFound += this.OnDhtSourceFound;
        this.Hubs.RegisterNetwork(this.Dht);
        this.Connections = new ConnectionManager(this.Listener, this.Hubs, this.Downloads, this.Uploads, this.Transfers, this);
        this.Favorites = new FavoriteHubStore(dataDirectory);
        this.PublicHubs = new PublicHubListService(dataDirectory);
        this.Share.Changed += this.OnShareChanged;
        this.Hubs.HubOpened += this.OnHubOpened;
        this.SaveSettings();
    }

    /// <summary>
    /// Method that opens the ports, starts the share scan and the download checks, and opens the auto-connect favorites.
    /// </summary>
    public Task StartAsync()
    {
        AppLog.Info($"Starting {ApplicationName} {ApplicationVersion}, data in {this.DataDirectory}");
        this.PruneUploadHistory();
        this.StartListener();
        this.StartDht();
        this.StartPortMapping();
        this.Downloads.Start(this.Connections);
        _ = this.Share.RefreshAsync(this.Settings.SharedFolders);
        foreach (FavoriteHub favorite in this.Favorites.GetAll())
        {
            if (!favorite.AutoConnect)
            {
                continue;
            }
            this.OpenHub(favorite.Address);
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// Method that opens a hub. Login data comes from the favorites when the address is a favorite.
    /// </summary>
    public IHub OpenHub(String address)
    {
        HubConnectOptions options = this.CreateConnectOptions(address);
        return this.Hubs.Open(options);
    }

    /// <summary>
    /// Method that builds the login options for an address from the favorites and the settings.
    /// </summary>
    public HubConnectOptions CreateConnectOptions(String address)
    {
        FavoriteHub? favorite = this.Favorites.Find(address);
        HubAddress? parsed = HubAddress.Parse(address);
        if (favorite == null && parsed != null)
        {
            favorite = this.Favorites.Find(parsed.ToString());
        }
        return new HubConnectOptions
        {
            Address = address,
            Nick = favorite?.Nick ?? String.Empty,
            Password = favorite?.Password ?? String.Empty,
            Encoding = favorite?.Encoding ?? String.Empty,
        };
    }

    /// <summary>
    /// Method that writes the settings to disk.
    /// </summary>
    public void SaveSettings()
    {
        JsonFile.Save(this._settingsPath, this.Settings);
    }

    /// <summary>
    /// Method that saves changed settings and applies them: ports, share folders and the identity on all hubs.
    /// </summary>
    public async Task ApplySettingsAsync(bool portsChanged, bool foldersChanged)
    {
        this.SaveSettings();
        this.ApplyLogSettings();
        if (portsChanged)
        {
            await this.Listener.StopAsync().ConfigureAwait(false);
            this.StartListener();
        }
        bool isDhtChanged = this.Dht.IsRunning != this.Settings.UseDht || (this.Settings.UseDht && this._dhtRequestedPort != this.Settings.DhtPort);
        if (isDhtChanged)
        {
            await this.Dht.StopAsync().ConfigureAwait(false);
            this.StartDht();
        }
        if (this.Settings.ConnectionMode != ConnectionMode.Automatic && this.PortMapper.Method.Length > 0)
        {
            // The mode was changed away from Automatic, so the router no longer has to forward the ports.
            await this.PortMapper.RemoveAsync().ConfigureAwait(false);
            this.ConnectionModeChanged?.Invoke(this, EventArgs.Empty);
        }
        this.StartPortMapping();
        if (foldersChanged)
        {
            _ = this.Share.RefreshAsync(this.Settings.SharedFolders);
        }
        await this.Hubs.SendIdentityToAllAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that counts connected hubs by the rights of the local user.
    /// </summary>
    public (Int32 Normal, Int32 Registered, Int32 Operator) GetHubCounts()
    {
        return this.Hubs.GetHubCounts();
    }

    /// <summary>
    /// Method that adds the text from the settings after a description.
    /// </summary>
    public String FormatDescription(String description)
    {
        return CombineDescription(description, this.Settings.DescriptionSuffix);
    }

    /// <summary>
    /// Method that joins a description and the text after it with a space. Either part may be empty.
    /// </summary>
    public static String CombineDescription(String description, String suffix)
    {
        String trimmedDescription = description.Trim();
        String trimmedSuffix = suffix.Trim();
        if (trimmedSuffix.Length == 0)
        {
            return trimmedDescription;
        }
        return trimmedDescription.Length == 0 ? trimmedSuffix : $"{trimmedDescription} {trimmedSuffix}";
    }

    /// <summary>
    /// Method that sends a UDP datagram from the client UDP port.
    /// </summary>
    public Task SendUdpAsync(String host, Int32 port, Byte[] data)
    {
        return this.Listener.SendUdpAsync(host, port, data);
    }

    /// <summary>
    /// Method that returns the TTH roots of all shared hashed files, in base32.
    /// </summary>
    public IReadOnlyList<String> GetSharedTths()
    {
        return this.Share.GetAllTths();
    }

    /// <summary>
    /// Method that closes all hubs and connections and stops the background tasks. A second call does nothing.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        bool wasDisposed = Interlocked.Exchange(ref this._disposed, 1) == 1;
        if (wasDisposed)
        {
            return;
        }
        AppLog.Info("Shutting down");
        this.Share.Changed -= this.OnShareChanged;
        await this.Hubs.CloseAllAsync().ConfigureAwait(false);
        await this.Connections.DisposeAsync().ConfigureAwait(false);
        await this.Dht.DisposeAsync().ConfigureAwait(false);
        this._portMappingTimer?.Dispose();
        await this.PortMapper.RemoveAsync().ConfigureAwait(false);
        await this.Listener.DisposeAsync().ConfigureAwait(false);
        this.Downloads.Dispose();
        this.Search.Dispose();
        this.PartialSharing.Dispose();
        this.Transfers.Dispose();
        this.Share.Dispose();
        this.Hashing.Dispose();
        this.HashStore.Dispose();
        this.UploadHistory.Dispose();
        this.Queue.Save();
    }

    /// <summary>
    /// Method that adds a DHT node given by hand as "address:port": it is contacted at once when the DHT runs, and kept in the settings
    /// for the next starts. It returns false when the text is not an IPv4 address and a port.
    /// </summary>
    public bool AddDhtNode(String text)
    {
        (String Ip, Int32 Port)? endPoint = DhtNetwork.ParseEndPoint(text);
        if (endPoint == null)
        {
            return false;
        }
        String normalized = $"{endPoint.Value.Ip}:{endPoint.Value.Port}";
        if (!this.Settings.DhtNodes.Contains(normalized, StringComparer.Ordinal))
        {
            this.Settings.DhtNodes.Add(normalized);
            this.SaveSettings();
        }
        this.Dht.AddNode(normalized);
        return true;
    }

    /// <summary>
    /// Method that starts the DHT when the setting is on. The router is asked to forward its UDP port too.
    /// </summary>
    private void StartDht()
    {
        if (!this.Settings.UseDht)
        {
            this.PortMapper.ExtraUdpPort = 0;
            return;
        }
        this._dhtRequestedPort = this.Settings.DhtPort;
        Byte[] key = Base32.Decode(this.Settings.DhtKey);
        Task start = this.Dht.StartAsync(this.Settings.DhtPort, key, this.Settings.DhtBootstrapUrl, [.. this.Settings.DhtNodes]);
        _ = start.ContinueWith(task => AppLog.Error("DHT: start failed", task.Exception!), TaskContinuationOptions.OnlyOnFaulted);
        this.PortMapper.ExtraUdpPort = this.Dht.IsRunning ? this.Dht.Port : 0;
    }

    /// <summary>
    /// Method that returns the files the DHT publishes: shared files of at least 1 MiB, and files that are downloading whose blocks are offered.
    /// </summary>
    private IReadOnlyList<DhtPublishedFile> GetDhtPublishedFiles()
    {
        List<DhtPublishedFile> files = [];
        foreach (String tth in this.Share.GetAllTths())
        {
            ShareFile? file = this.Share.FindByTth(tth);
            if (file != null && file.Size >= DhtOptions.MinimumPublishSize)
            {
                files.Add(new DhtPublishedFile { Tth = tth, Size = file.Size, });
            }
        }
        foreach ((String Tth, Int64 Size) partial in this.Downloads.GetOfferedPartialFiles())
        {
            files.Add(new DhtPublishedFile { Tth = partial.Tth, Size = partial.Size, IsPartial = true, });
        }
        return files;
    }

    /// <summary>
    /// Method that adds a user the DHT found as a source of a queued file. Users with only part of the file are added when they
    /// answer with their blocks (partial file sharing).
    /// </summary>
    private void OnDhtSourceFound(Object? sender, DhtSourceFoundEventArgs args)
    {
        if (!args.IsPartial)
        {
            this.Downloads.AddSource(this.Dht, args.User, args.Tth);
        }
    }

    /// <summary>
    /// Method that starts the port mapping in the background when the mode is Automatic, and repeats it every 20 minutes,
    /// which is before the lifetime of a mapping ends.
    /// </summary>
    private void StartPortMapping()
    {
        this._portMappingTimer?.Dispose();
        this._portMappingTimer = null;
        if (this.Settings.ConnectionMode != ConnectionMode.Automatic)
        {
            return;
        }
        this._portMappingTimer = new Timer(state => _ = Task.Run(this.MapPortsAsync), null, TimeSpan.Zero, TimeSpan.FromMinutes(20));
    }

    /// <summary>
    /// Method that asks the router to forward the ports. When the result changes whether other clients can connect to this one,
    /// the hubs get the new mode and the interface is told.
    /// </summary>
    private async Task MapPortsAsync()
    {
        bool entered = await this._portMappingGate.WaitAsync(0).ConfigureAwait(false);
        if (!entered)
        {
            return;
        }
        try
        {
            bool wasMapped = this.PortMapper.IsMapped;
            bool isMapped = false;
            try
            {
                isMapped = await this.PortMapper.MapAsync(this.Listener.TcpPort, this.Listener.UdpPort, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                AppLog.Warn($"Port mapping failed: {exception.Message}");
            }
            this.ConnectionModeChanged?.Invoke(this, EventArgs.Empty);
            if (isMapped != wasMapped)
            {
                await this.Hubs.SendIdentityToAllAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            this._portMappingGate.Release();
        }
    }

    /// <summary>
    /// Method that blocks a user and stops the uploads to that user that are running now.
    /// It returns the number of stopped uploads.
    /// </summary>
    public Int32 BlockUser(AccessEntry entry)
    {
        this.Access.Block(entry);
        return this.StopUploads(transfer => AccessList.Matches(entry, transfer.HubAddress, transfer.Nick, transfer.Cid, transfer.Ip), UploadResult.Blocked);
    }

    /// <summary>
    /// Method that switches between two modes: everyone except blocked users may browse and download,
    /// or only allowed users may. Turning on the second mode stops the running uploads to users who are not allowed.
    /// It returns the number of stopped uploads.
    /// </summary>
    public Int32 SetAllowedUsersOnly(bool allowedOnly)
    {
        this.Settings.AllowedUsersOnly = allowedOnly;
        this.SaveSettings();
        AppLog.Info(allowedOnly ? "Only allowed users may browse and download now" : "Everyone except blocked users may browse and download now");
        if (!allowedOnly)
        {
            return 0;
        }
        return this.StopUploads(transfer => this.Access.FindAllowed(transfer.HubAddress, transfer.Nick, transfer.Cid) == null, UploadResult.NotAllowed);
    }

    /// <summary>
    /// Method that stops the running uploads that match a condition and returns how many it stopped.
    /// </summary>
    private Int32 StopUploads(Func<Transfer, bool> matches, UploadResult reason)
    {
        Int32 stopped = 0;
        foreach (Transfer transfer in this.Transfers.GetAll())
        {
            bool isUpload = transfer.Direction == TransferDirection.Upload;
            bool stop = isUpload && matches(transfer);
            if (!stop)
            {
                continue;
            }
            transfer.RequestStop(reason);
            stopped++;
        }
        return stopped;
    }

    /// <summary>
    /// Method that stops a running upload and refuses its file to the same user until the app closes.
    /// </summary>
    public void BlockTransfer(Transfer transfer)
    {
        BlockedFile file = new()
        {
            Nick = transfer.Nick,
            HubName = transfer.HubName,
            HubAddress = transfer.HubAddress,
            Cid = transfer.Cid,
            Identifier = transfer.Identifier,
            FileName = transfer.FileName,
        };
        this.Access.BlockFile(file);
        transfer.RequestStop(UploadResult.FileBlocked);
    }

    /// <summary>
    /// Method that removes upload history entries older than the kept number of days.
    /// </summary>
    public void PruneUploadHistory()
    {
        try
        {
            this.UploadHistory.Prune(this.Settings.UploadHistoryDays);
        }
        catch (Exception exception)
        {
            AppLog.Error("Pruning the upload history failed", exception);
        }
    }

    /// <summary>
    /// Method that fills in missing settings on the first start: nick, PID, ports and download folder.
    /// </summary>
    private void ApplyDefaults()
    {
        // Version 0 settings used windows-1250 as the NMDC default, which shows Cyrillic hubs as broken text.
        if (this.Settings.Version < 1)
        {
            bool isOldDefault = this.Settings.NmdcEncoding == "windows-1250";
            if (isOldDefault)
            {
                this.Settings.NmdcEncoding = NmdcTextCodec.AutoName;
            }
            this.Settings.Version = 1;
        }

        // Version 2 added more public hub lists. Lists the user removed stay removed, only new defaults are added.
        if (this.Settings.Version < 2)
        {
            foreach (String url in AppSettings.GetDefaultHubListUrls())
            {
                bool known = this.Settings.HubListUrls.Contains(url, StringComparer.OrdinalIgnoreCase);
                if (!known)
                {
                    this.Settings.HubListUrls.Add(url);
                }
            }
            this.Settings.Version = 2;
        }
        if (this.Settings.Nick.Length == 0)
        {
            this.Settings.Nick = $"user{RandomNumberGenerator.GetInt32(10000, 99999)}";
        }
        if (!Base32.IsValid(this.Settings.DhtKey, TigerHash.HashSize))
        {
            this.Settings.DhtKey = Base32.Encode(RandomNumberGenerator.GetBytes(TigerHash.HashSize));
        }
        bool isValidPid = Base32.IsValid(this.Settings.Pid, TigerHash.HashSize);
        if (!isValidPid)
        {
            this.Settings.Pid = Base32.Encode(RandomNumberGenerator.GetBytes(TigerHash.HashSize));
        }
        if (this.Settings.TcpPort == 0)
        {
            this.Settings.TcpPort = RandomNumberGenerator.GetInt32(10000, 60000);
        }
        if (this.Settings.UdpPort == 0)
        {
            this.Settings.UdpPort = this.Settings.TcpPort;
        }
        if (this.Settings.DownloadDirectory.Length == 0)
        {
            this.Settings.DownloadDirectory = AppPaths.GetDefaultDownloadDirectory();
        }
        this.Cid = Base32.Encode(TigerHash.Compute(Base32.Decode(this.Settings.Pid)));
    }

    /// <summary>
    /// Method that passes the log level, the log file switch and the enabled categories to the log.
    /// </summary>
    public void ApplyLogSettings()
    {
        AppSettings settings = this.Settings;
        LogLevel level = LogLevel.Info;
        bool parsed = Enum.TryParse(settings.LogLevel, true, out level);
        if (!parsed)
        {
            level = LogLevel.Info;
        }
        HashSet<LogCategory> categories = [LogCategory.General];
        AddCategory(categories, settings.LogHubs, LogCategory.Hub);
        AddCategory(categories, settings.LogChat, LogCategory.Chat);
        AddCategory(categories, settings.LogProtocol, LogCategory.Protocol);
        AddCategory(categories, settings.LogPeers, LogCategory.Peer);
        AddCategory(categories, settings.LogSearches, LogCategory.Search);
        AddCategory(categories, settings.LogShare, LogCategory.Share);
        AddCategory(categories, settings.LogTransfers, LogCategory.Transfer);
        AppLog.Configure(level, settings.WriteLogFile, categories);
    }

    /// <summary>
    /// Method that adds a category to the set when its switch is on.
    /// </summary>
    private static void AddCategory(HashSet<LogCategory> categories, bool isEnabled, LogCategory category)
    {
        if (isEnabled)
        {
            categories.Add(category);
        }
    }

    /// <summary>
    /// Method that starts the listener on the configured ports. When they are taken, free ports are used and stored.
    /// </summary>
    private void StartListener()
    {
        try
        {
            this.Listener.Start(this.Settings.TcpPort, this.Settings.UdpPort);
        }
        catch (SocketException exception)
        {
            AppLog.Warn($"Ports {this.Settings.TcpPort}/{this.Settings.UdpPort} are not free ({exception.SocketErrorCode}), using free ports");
            this.Listener.Start(0, 0);
            this.Settings.TcpPort = this.Listener.TcpPort;
            this.Settings.UdpPort = this.Listener.UdpPort;
            this.SaveSettings();
        }
    }

    /// <summary>
    /// Method that follows a newly opened hub, so a successful login is added to the recent hubs.
    /// </summary>
    private void OnHubOpened(Object? sender, IHub hub)
    {
        hub.StateChanged += this.OnHubStateChanged;
    }

    /// <summary>
    /// Method that records a hub in the recent hubs after the login finished.
    /// </summary>
    private void OnHubStateChanged(Object? sender, EventArgs args)
    {
        if (sender is not IHub hub || hub.State != HubState.Connected)
        {
            return;
        }
        RecentHub entry = new()
        {
            Address = hub.Address,
            Name = hub.Name,
            Description = hub.Topic,
            LastConnected = DateTime.Now,
        };
        lock (this.Settings.RecentHubs)
        {
            this.Settings.RecentHubs.RemoveAll(recent => String.Equals(recent.Address, hub.Address, StringComparison.OrdinalIgnoreCase));
            this.Settings.RecentHubs.Insert(0, entry);
            Int32 extra = this.Settings.RecentHubs.Count - 30;
            if (extra > 0)
            {
                this.Settings.RecentHubs.RemoveRange(30, extra);
            }
        }
        this.SaveSettings();
        this.RecentHubsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that removes a hub from the recent hubs.
    /// </summary>
    public void RemoveRecentHub(String address)
    {
        lock (this.Settings.RecentHubs)
        {
            this.Settings.RecentHubs.RemoveAll(recent => String.Equals(recent.Address, address, StringComparison.OrdinalIgnoreCase));
        }
        this.SaveSettings();
        this.RecentHubsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that sends the new share size to the hubs after hashing finished files.
    /// </summary>
    private void OnShareChanged(Object? sender, EventArgs args)
    {
        _ = this.Hubs.SendIdentityToAllAsync();
    }

    /// <summary>
    /// Event raised after the recent hubs changed.
    /// </summary>
    public event EventHandler? RecentHubsChanged;

    /// <summary>
    /// Folder with settings, hash database, queue and file lists.
    /// </summary>
    public String DataDirectory { get; }

    /// <summary>
    /// User settings.
    /// </summary>
    public AppSettings Settings { get; }

    /// <summary>
    /// Hash database.
    /// </summary>
    public HashStore HashStore { get; }

    /// <summary>
    /// Background hasher.
    /// </summary>
    public HashManager Hashing { get; }

    /// <summary>
    /// Share of the local user.
    /// </summary>
    public ShareManager Share { get; }

    /// <summary>
    /// TCP and UDP listener.
    /// </summary>
    public Listener Listener { get; }

    /// <summary>
    /// Open hubs.
    /// </summary>
    public HubManager Hubs { get; }

    /// <summary>
    /// Searches and their results.
    /// </summary>
    public SearchManager Search { get; }

    /// <summary>
    /// Download queue.
    /// </summary>
    public DownloadQueue Queue { get; }

    /// <summary>
    /// Running transfers.
    /// </summary>
    public TransferTracker Transfers { get; }

    /// <summary>
    /// Download manager.
    /// </summary>
    public DownloadManager Downloads { get; }

    /// <summary>
    /// Record of past upload requests.
    /// </summary>
    public UploadHistory UploadHistory { get; }

    /// <summary>
    /// Folder with the file lists of users you browsed.
    /// </summary>
    public String FileListDirectory { get; }

    /// <summary>
    /// Upload manager.
    /// </summary>
    public UploadManager Uploads { get; }

    /// <summary>
    /// Allowed and blocked users, and files refused until the app closes.
    /// </summary>
    public AccessList Access { get; }

    /// <summary>
    /// Peer connection manager.
    /// </summary>
    public ConnectionManager Connections { get; }

    /// <summary>
    /// Private messages over direct encrypted connections with other clients.
    /// </summary>
    public PeerChatManager PeerChats => this.Connections.PeerChats;

    /// <summary>
    /// Partial file sharing: blocks of files that are downloading, offered to and taken from other users.
    /// </summary>
    public PartialSharing PartialSharing { get; }

    /// <summary>
    /// The DHT, which finds sources of files without a hub. It runs while Settings.UseDht is on.
    /// </summary>
    public DhtNetwork Dht { get; }

    /// <summary>
    /// Favorite hubs.
    /// </summary>
    public FavoriteHubStore Favorites { get; }

    /// <summary>
    /// Public hub list loader.
    /// </summary>
    public PublicHubListService PublicHubs { get; }

    /// <summary>
    /// Default nick.
    /// </summary>
    public String Nick => this.Settings.Nick;

    /// <summary>
    /// Default description.
    /// </summary>
    public String Description => this.Settings.Description;

    /// <summary>
    /// E-mail.
    /// </summary>
    public String Email => this.Settings.Email;

    /// <summary>
    /// Shared bytes of hashed files.
    /// </summary>
    public Int64 ShareSize => this.Share.TotalSize;

    /// <summary>
    /// Number of shared hashed files.
    /// </summary>
    public Int32 SharedFiles => this.Share.TotalFiles;

    /// <summary>
    /// Number of upload slots.
    /// </summary>
    public Int32 UploadSlots => this.Settings.UploadSlots;

    /// <summary>
    /// Number of free upload slots.
    /// </summary>
    public Int32 FreeSlots => this.Uploads.FreeSlots;

    /// <summary>
    /// Connection mode.
    /// </summary>
    public ConnectionMode Mode
    {
        get
        {
            // Hubs are told active or passive. Automatic counts as active while the router forwards the ports.
            bool isActive = this.Settings.ConnectionMode == ConnectionMode.Active
                || (this.Settings.ConnectionMode == ConnectionMode.Automatic && this.PortMapper.IsMapped);
            return isActive ? ConnectionMode.Active : ConnectionMode.Passive;
        }
    }

    /// <summary>
    /// Port mapping in the router, used in the mode Automatic.
    /// </summary>
    public PortMapper PortMapper { get; } = new();

    /// <summary>
    /// Event raised when a port mapping attempt finished, which can change whether the client works as active or passive.
    /// </summary>
    public event EventHandler? ConnectionModeChanged;

    /// <summary>
    /// TCP port in use.
    /// </summary>
    public Int32 TcpPort => this.Listener.TcpPort;

    /// <summary>
    /// UDP port in use.
    /// </summary>
    public Int32 UdpPort => this.Listener.UdpPort;

    /// <summary>
    /// External IP address from the settings.
    /// </summary>
    public String ExternalIp
    {
        get
        {
            if (this.Settings.ExternalIp.Length > 0)
            {
                return this.Settings.ExternalIp;
            }
            bool useRouterAddress = this.Settings.ConnectionMode == ConnectionMode.Automatic && this.PortMapper.IsMapped;
            return useRouterAddress ? this.PortMapper.ExternalAddress : String.Empty;
        }
    }

    /// <summary>
    /// Public IPv4 address that a connected hub reported for this client, or empty.
    /// </summary>
    public String ReportedIp
    {
        get
        {
            foreach (IHub hub in this.Hubs.GetHubs())
            {
                String? address = hub.OwnIp;
                if (address != null && PortMapper.IsPublicAddress(address))
                {
                    return address;
                }
            }
            return String.Empty;
        }
    }

    /// <summary>
    /// Private ID in base32.
    /// </summary>
    public String Pid => this.Settings.Pid;

    /// <summary>
    /// Client ID in base32.
    /// </summary>
    public String Cid { get; private set; } = String.Empty;

    /// <summary>
    /// Default NMDC encoding name.
    /// </summary>
    public String DefaultNmdcEncoding => this.Settings.NmdcEncoding;

    /// <summary>
    /// Whether the client tag only carries the client name and version.
    /// </summary>
    public bool UseMinimalTag => this.Settings.TagStyle == "Minimal";

    /// <summary>
    /// Whether file data is compressed with zlib on peer connections when the other client supports it.
    /// </summary>
    public bool CompressTransfers => this.Settings.CompressTransfers;

    /// <summary>
    /// Whether a direct connection is tried when both sides are in passive mode (NAT traversal).
    /// </summary>
    public bool AllowNatTraversal => this.Settings.AllowNatTraversal;

    /// <summary>
    /// Whether searches of passive users who announce NAT traversal are answered while this client is passive too.
    /// </summary>
    public bool AnswerPassiveSearchesWithNatTraversal => this.Settings.AnswerPassiveSearchesWithNatTraversal;

    /// <summary>
    /// Whether hubs may send groups of lines compressed with zlib.
    /// </summary>
    public bool AllowHubCompression => this.Settings.AllowHubCompression;

    /// <summary>
    /// Whether an ADC hub that asks for it gets a bloom filter over the hashes of the shared files.
    /// </summary>
    public bool SendBloomFilter => this.Settings.SendBloomFilter;

    /// <summary>
    /// Whether hubs may define their own menu entries.
    /// </summary>
    public bool AllowHubUserCommands => this.Settings.AllowHubUserCommands;

    /// <summary>
    /// Whether private messages may go over a direct encrypted connection with the other client (the ADC extension CCPM).
    /// </summary>
    public bool AllowPeerChat => this.Settings.AllowPeerChat;

    /// <summary>
    /// Whether blocks of files that are still downloading are offered to other users (partial file sharing).
    /// </summary>
    public bool SharePartialFiles => this.Settings.SharePartialFiles;

    /// <summary>
    /// Whether the client takes part in the DHT.
    /// </summary>
    public bool UsesDht => this.Settings.UseDht;

    /// <summary>
    /// Whether other clients can open connections to this client over IPv6. This needs active mode set by hand,
    /// because a port the router opened with NAT-PMP or UPnP leads to the IPv4 address only.
    /// </summary>
    public bool AcceptsIpv6Connections => this.Settings.ConnectionMode == ConnectionMode.Active;

    /// <summary>
    /// Certificate and key for encrypted connections with other clients, or null when these connections are turned off in the settings.
    /// The identity is loaded from the data folder, or created there, the first time it is needed.
    /// </summary>
    public TlsIdentity? TlsIdentity
    {
        get
        {
            if (!this.Settings.EncryptPeerConnections)
            {
                return null;
            }
            lock (this._identitySync)
            {
                this._tlsIdentity ??= TlsIdentity.LoadOrCreate(this.DataDirectory);
                return this._tlsIdentity;
            }
        }
    }

    /// <summary>
    /// Client name sent to hubs.
    /// </summary>
    public String ClientName => this.HasCustomClientName ? this.Settings.CustomClientName.Trim() : DefaultClientName;

    /// <summary>
    /// Client name without spaces for NMDC.
    /// </summary>
    public String ClientTag => this.HasCustomClientName ? this.Settings.CustomClientName.Trim().Replace(" ", String.Empty) : DefaultClientName;

    /// <summary>
    /// Client version sent to hubs. A custom version is only used together with a custom client name.
    /// </summary>
    public String ClientVersion => this.HasCustomClientName && this.Settings.CustomClientVersion.Trim().Length > 0 ? this.Settings.CustomClientVersion.Trim() : ApplicationVersion;

    /// <summary>
    /// Whether the settings name another client name than the own one.
    /// </summary>
    private bool HasCustomClientName => this.Settings.CustomClientName.Trim().Length > 0;

    private readonly String _settingsPath;
    private readonly Lock _identitySync = new();
    private readonly SemaphoreSlim _portMappingGate = new(1, 1);
    private Timer? _portMappingTimer;
    private Int32 _dhtRequestedPort;
    private TlsIdentity? _tlsIdentity;
    // 1 after DisposeAsync started, so a second call returns at once.
    private Int32 _disposed;
}
