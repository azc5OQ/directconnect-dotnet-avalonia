using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that edits the settings other users and hubs depend on: identity, client tag, connection, transfers, logging and hub lists.
/// The look of the window is on the local client settings page.
/// </summary>
public sealed class SettingsViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that copies the current settings into the edit fields.
    /// </summary>
    public SettingsViewModel(MainWindowViewModel shell) : base(shell, "Settings", "IconSettings", false)
    {
        this.OnSaveCommand = new(this.OnSaveAsync);
        this.AllSections = [.. this.Sections, .. this.LocalSettings.Sections];
        this.LocalSettings.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(LocalSettingsViewModel.HasUnsavedChanges))
            {
                this.OnPropertyChanged(nameof(this.HasUnsavedChanges));
                this.OnPropertyChanged(nameof(this.SaveStateText));
            }
        };
        shell.Client.ConnectionModeChanged += (sender, args) => UiDispatcher.Post(() =>
        {
            this.OnPropertyChanged(nameof(this.PortMappingText));
            this.OnPropertyChanged(nameof(this.IdentityPreview));
        });
        shell.Client.Dht.StatusChanged += (sender, args) => UiDispatcher.Post(() => this.OnPropertyChanged(nameof(this.DhtStatusText)));
        this.OnAddDhtNodeCommand = new(this.OnAddDhtNode);
        this.OnDiscardCommand = new(this.OnDiscard);
        this.OnBrowseDownloadFolderCommand = new(this.OnBrowseDownloadFolderAsync);
        this.OnUseDefaultDownloadFolderCommand = new(this.OnUseDefaultDownloadFolder);
        this.OnOpenLogFolderCommand = new(this.OnOpenLogFolder);
        this._selectedLogLevel = this.LogLevelOptions[1];
        this._selectedEncoding = EncodingOption.All[0];
        this.LoadFromSettings();
        this.PropertyChanged += this.OnFieldChanged;
    }

    /// <summary>
    /// Method that reloads the edit fields when the page is shown. Unsaved edits from an earlier visit are kept.
    /// </summary>
    public override void OnActivated()
    {
        base.OnActivated();
        if (this._hasUnsavedChanges)
        {
            return;
        }
        this.LoadFromSettings();
    }

    /// <summary>
    /// Method that marks the page as changed when one of the edit fields changed.
    /// </summary>
    private void OnFieldChanged(Object? sender, PropertyChangedEventArgs args)
    {
        if (this._loading || args.PropertyName == null)
        {
            return;
        }
        bool isField = _fieldNames.Contains(args.PropertyName);
        if (!isField)
        {
            return;
        }
        this.HasUnsavedChanges = true;
    }

    /// <summary>
    /// Method that copies the settings into the edit fields and clears the changed state.
    /// </summary>
    private void LoadFromSettings()
    {
        this._loading = true;
        try
        {
            this.CopyFromSettings();
        }
        finally
        {
            this._loading = false;
        }
        this.HasUnsavedChanges = false;
    }

    /// <summary>
    /// Method that copies each setting into its edit field.
    /// </summary>
    private void CopyFromSettings()
    {
        AppSettings settings = this.Shell.Client.Settings;
        this.Nick = settings.Nick;
        this.Description = settings.Description;
        this.DescriptionSuffix = settings.DescriptionSuffix;
        this.Email = settings.Email;
        this.IsMinimalTag = settings.TagStyle == "Minimal";
        this.ClientName = settings.CustomClientName;
        this.ClientVersion = settings.CustomClientVersion;
        this.SelectedMode = settings.ConnectionMode;
        this.TcpPortText = settings.TcpPort.ToString(CultureInfo.InvariantCulture);
        this.UdpPortText = settings.UdpPort.ToString(CultureInfo.InvariantCulture);
        this.ExternalIp = settings.ExternalIp;
        this.SelectedEncoding = EncodingOption.Find(EncodingOption.All, settings.NmdcEncoding);
        this.DownloadDirectory = settings.DownloadDirectory;
        this.UploadSlots = settings.UploadSlots;
        this.MaxDownloads = settings.MaxDownloads;
        this.SourcesPerFile = settings.SourcesPerFile;
        this.CompressTransfers = settings.CompressTransfers;
        this.EncryptPeerConnections = settings.EncryptPeerConnections;
        this.AllowNatTraversal = settings.AllowNatTraversal;
        this.AnswerPassiveSearchesWithNatTraversal = settings.AnswerPassiveSearchesWithNatTraversal;
        this.SearchResultsForActiveUsers = settings.SearchResultsForActiveUsers;
        this.SearchResultsForPassiveUsers = settings.SearchResultsForPassiveUsers;
        this.AllowHubCompression = settings.AllowHubCompression;
        this.SendBloomFilter = settings.SendBloomFilter;
        this.AllowHubUserCommands = settings.AllowHubUserCommands;
        this.AcceptLinks = settings.AcceptLinks;
        this.AllowPeerChat = settings.AllowPeerChat;
        this.SharePartialFiles = settings.SharePartialFiles;
        this.UseDht = settings.UseDht;
        this.DhtPortText = settings.DhtPort.ToString(CultureInfo.InvariantCulture);
        this.DhtBootstrapUrl = settings.DhtBootstrapUrl;
        this.DhtNodesText = String.Join(Environment.NewLine, settings.DhtNodes);
        this.WriteLogFile = settings.WriteLogFile;
        this.LogHubs = settings.LogHubs;
        this.LogChat = settings.LogChat;
        this.LogProtocol = settings.LogProtocol;
        this.LogPeers = settings.LogPeers;
        this.LogSearches = settings.LogSearches;
        this.LogShare = settings.LogShare;
        this.LogTransfers = settings.LogTransfers;
        LogLevel level = LogLevel.Info;
        bool parsed = Enum.TryParse(settings.LogLevel, true, out level);
        LogLevelOption? option = this.LogLevelOptions.FirstOrDefault(candidate => candidate.Level == level);
        this.SelectedLogLevel = parsed && option != null ? option : this.LogLevelOptions[1];
        this.HubListUrlsText = String.Join(Environment.NewLine, settings.HubListUrls);
    }

    /// <summary>
    /// Method that validates and stores the edit fields, then applies ports, identity and logging.
    /// </summary>
    private async Task OnSaveAsync()
    {
        try
        {
            // The sections about this computer are saved first. They need no check, so a wrong value in a hub section does not hold them back.
            this.LocalSettings.OnSaveCommand.Execute(null);
            AppSettings settings = this.Shell.Client.Settings;
            Int32 tcpPort = 0;
            Int32 udpPort = 0;
            bool validTcp = Int32.TryParse(this.TcpPortText, NumberStyles.Integer, CultureInfo.InvariantCulture, out tcpPort);
            bool validUdp = Int32.TryParse(this.UdpPortText, NumberStyles.Integer, CultureInfo.InvariantCulture, out udpPort);
            Int32 dhtPort = 0;
            bool validDht = Int32.TryParse(this.DhtPortText, NumberStyles.Integer, CultureInfo.InvariantCulture, out dhtPort);
            if (!validTcp || !validUdp || !validDht || tcpPort < 1 || tcpPort > 65535 || udpPort < 1 || udpPort > 65535 || dhtPort < 1024 || dhtPort > 65535)
            {
                this.Shell.ShowNotice("Ports must be numbers from 1 to 65535, and the DHT port from 1024 to 65535.", true);
                return;
            }
            List<String> dhtNodes = this.DhtNodesText
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            String? badNode = dhtNodes.FirstOrDefault(text => DcAvalonia.Core.Dht.DhtNetwork.ParseEndPoint(text) == null);
            if (badNode != null)
            {
                this.Shell.ShowNotice($"\"{badNode}\" is not a DHT node. Write an IPv4 address and a port, for example 203.0.113.5:6250.", true);
                return;
            }
            String nick = this.Nick.Trim();
            if (nick.Length == 0)
            {
                this.Shell.ShowNotice("The nick must not be empty.", true);
                return;
            }
            String downloadFolder = this.DownloadDirectory.Trim();
            downloadFolder = downloadFolder.Length == 0 ? AppPaths.GetDefaultDownloadDirectory() : downloadFolder;
            bool folderChanged = downloadFolder != settings.DownloadDirectory;
            if (folderChanged)
            {
                bool writable = await PlatformStorage.CanWriteAsync(downloadFolder);
                if (!writable)
                {
                    this.Shell.ShowNotice(PlatformStorage.GetWriteError(downloadFolder), true);
                    return;
                }
            }
            bool portsChanged = tcpPort != settings.TcpPort || udpPort != settings.UdpPort;
            settings.Nick = nick;
            settings.Description = this.Description.Trim();
            settings.DescriptionSuffix = this.DescriptionSuffix.Trim();
            settings.Email = this.Email.Trim();
            settings.TagStyle = this.IsMinimalTag ? "Minimal" : "Standard";
            settings.CustomClientName = this.ClientName.Trim();
            settings.CustomClientVersion = this.ClientVersion.Trim();
            settings.ConnectionMode = this._selectedMode;
            settings.TcpPort = tcpPort;
            settings.UdpPort = udpPort;
            settings.ExternalIp = this.ExternalIp.Trim();
            settings.NmdcEncoding = this.SelectedEncoding.Name;
            settings.DownloadDirectory = downloadFolder;
            settings.UploadSlots = Math.Clamp(this.UploadSlots, 1, 100);
            settings.MaxDownloads = Math.Clamp(this.MaxDownloads, 1, 100);
            settings.SourcesPerFile = Math.Clamp(this.SourcesPerFile, 1, 10);
            settings.CompressTransfers = this.CompressTransfers;
            settings.EncryptPeerConnections = this.EncryptPeerConnections;
            settings.AllowNatTraversal = this.AllowNatTraversal;
            settings.AnswerPassiveSearchesWithNatTraversal = this.AnswerPassiveSearchesWithNatTraversal;
            settings.SearchResultsForActiveUsers = Math.Clamp(this.SearchResultsForActiveUsers, 1, SearchManager.MaxResultsForActiveUsers);
            settings.SearchResultsForPassiveUsers = Math.Clamp(this.SearchResultsForPassiveUsers, 1, SearchManager.MaxResultsForPassiveUsers);
            settings.AllowHubCompression = this.AllowHubCompression;
            settings.SendBloomFilter = this.SendBloomFilter;
            settings.AllowHubUserCommands = this.AllowHubUserCommands;
            settings.AcceptLinks = this.AcceptLinks;
            settings.AllowPeerChat = this.AllowPeerChat;
            settings.SharePartialFiles = this.SharePartialFiles;
            settings.UseDht = this.UseDht;
            settings.DhtPort = dhtPort;
            settings.DhtBootstrapUrl = this.DhtBootstrapUrl.Trim();
            settings.DhtNodes = dhtNodes;
            settings.WriteLogFile = this.WriteLogFile;
            settings.LogHubs = this.LogHubs;
            settings.LogChat = this.LogChat;
            settings.LogProtocol = this.LogProtocol;
            settings.LogPeers = this.LogPeers;
            settings.LogSearches = this.LogSearches;
            settings.LogShare = this.LogShare;
            settings.LogTransfers = this.LogTransfers;
            settings.LogLevel = this.SelectedLogLevel.Level.ToString();
            settings.HubListUrls = this.HubListUrlsText
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            await this.Shell.Client.ApplySettingsAsync(portsChanged, false);
            this.DownloadDirectory = downloadFolder;
            this.HasUnsavedChanges = false;
            this.OnPropertyChanged(nameof(this.DownloadFolderNote));
            this.Shell.ShowNotice("Settings saved. A new nick is used on the next hub connection.", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Saving settings failed", exception);
            this.Shell.ShowNotice($"Saving failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that drops the unsaved edits and shows the stored settings again.
    /// </summary>
    private void OnDiscard()
    {
        this.LocalSettings.OnDiscardCommand.Execute(null);
        this.LoadFromSettings();
        this.Shell.ShowNotice("Unsaved changes were discarded.", false);
    }

    /// <summary>
    /// Method that asks for the download folder.
    /// </summary>
    private async Task OnBrowseDownloadFolderAsync()
    {
        String? path = await StorageService.PickFolderAsync("Download folder");
        if (path == null)
        {
            return;
        }
        if (path.Length == 0)
        {
            this.Shell.ShowNotice(StorageService.NoLocalPathMessage, true);
            return;
        }
        bool writable = await PlatformStorage.CanWriteAsync(path);
        if (!writable)
        {
            this.Shell.ShowNotice(PlatformStorage.GetWriteError(path), true);
            return;
        }
        this.DownloadDirectory = path;
    }

    /// <summary>
    /// Method that puts the default download folder into the field.
    /// </summary>
    private void OnUseDefaultDownloadFolder()
    {
        this.DownloadDirectory = AppPaths.GetDefaultDownloadDirectory();
    }

    /// <summary>
    /// Method that opens the folder with the log file.
    /// </summary>
    private void OnOpenLogFolder()
    {
        String? folder = Path.GetDirectoryName(AppLog.FilePath ?? String.Empty);
        bool status = String.IsNullOrEmpty(folder);
        if (status)
        {
            return;
        }
        StorageService.OpenFolder(folder!);
    }

    /// <summary>
    /// Method that raises the change of the preview when a field it uses changed.
    /// </summary>
    private void SetPreviewField<T>(ref T field, T value, String propertyName)
    {
        bool changed = this.SetProperty(ref field, value, propertyName);
        if (changed)
        {
            this.OnPropertyChanged(nameof(this.IdentityPreview));
        }
    }

    /// <summary>
    /// Command to save the settings.
    /// </summary>
    public AsyncRelayCommand OnSaveCommand { get; }

    /// <summary>
    /// Command to drop the unsaved edits.
    /// </summary>
    public RelayCommand OnDiscardCommand { get; }

    /// <summary>
    /// Whether an edit field differs from the stored settings.
    /// </summary>
    public bool HasUnsavedChanges
    {
        get => this._hasUnsavedChanges || this.LocalSettings.HasUnsavedChanges;
        private set
        {
            bool changed = this.SetProperty(ref this._hasUnsavedChanges, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.SaveStateText));
            }
        }
    }

    /// <summary>
    /// Text next to the Save button.
    /// </summary>
    public String SaveStateText => this.HasUnsavedChanges ? "You have unsaved changes. A change of the look is shown as a preview. Save keeps all changes." : "All changes are saved.";

    /// <summary>
    /// View model of the sections about this computer: look, layout and what the client stores.
    /// </summary>
    public LocalSettingsViewModel LocalSettings => this.Shell.LocalSettings;

    /// <summary>
    /// All sections of the page: first those hubs and other users are affected by, then those about this computer.
    /// </summary>
    public IReadOnlyList<SettingsSection> AllSections { get; private set; } = [];

    /// <summary>
    /// Index of the selected section in AllSections.
    /// </summary>
    public Int32 SelectedCombinedIndex
    {
        get => this._selectedCombinedIndex;
        set
        {
            Int32 index = Math.Max(0, value);
            bool changed = this.SetProperty(ref this._selectedCombinedIndex, index);
            if (!changed)
            {
                return;
            }
            if (index < this.Sections.Count)
            {
                this.SelectedSectionIndex = index;
            }
            else
            {
                this.LocalSettings.SelectedSectionIndex = index - this.Sections.Count;
            }
            this.OnPropertyChanged(nameof(this.IsLocalSectionSelected));
        }
    }

    /// <summary>
    /// Whether the selected section is one about this computer.
    /// </summary>
    public bool IsLocalSectionSelected => this._selectedCombinedIndex >= this.Sections.Count;

    /// <summary>
    /// Method that selects a section about this computer by its index among those sections.
    /// </summary>
    public void SelectLocalSection(Int32 localIndex)
    {
        this.SelectedCombinedIndex = this.Sections.Count + localIndex;
    }

    /// <summary>
    /// Command to pick the download folder.
    /// </summary>
    public AsyncRelayCommand OnBrowseDownloadFolderCommand { get; }

    /// <summary>
    /// Command to use the default download folder.
    /// </summary>
    public RelayCommand OnUseDefaultDownloadFolderCommand { get; }

    /// <summary>
    /// Command to open the log folder.
    /// </summary>
    public RelayCommand OnOpenLogFolderCommand { get; }

    /// <summary>
    /// Sections in the section list.
    /// </summary>
    public IReadOnlyList<SettingsSection> Sections { get; } =
    [
        new SettingsSection("Identity", "IconUsers"),
        new SettingsSection("Client tag", "IconTag"),
        new SettingsSection("Connection", "IconPlug"),
        new SettingsSection("Transfers", "IconTransfers"),
        new SettingsSection("Log", "IconLog"),
        new SettingsSection("Hub lists", "IconGlobe"),
    ];

    /// <summary>
    /// Index of the section shown on the right.
    /// </summary>
    public Int32 SelectedSectionIndex
    {
        get => this._selectedSectionIndex;
        set => this.SetProperty(ref this._selectedSectionIndex, Math.Max(0, value));
    }

    /// <summary>
    /// Text encodings offered for NMDC hubs.
    /// </summary>
    public IReadOnlyList<EncodingOption> Encodings => EncodingOption.All;

    /// <summary>
    /// Minimum log levels.
    /// </summary>
    public IReadOnlyList<LogLevelOption> LogLevelOptions { get; } =
    [
        new LogLevelOption(LogLevel.Debug, "Debug (everything, needed for protocol traffic)"),
        new LogLevelOption(LogLevel.Info, "Information"),
        new LogLevelOption(LogLevel.Warning, "Warnings and errors"),
        new LogLevelOption(LogLevel.Error, "Errors only"),
    ];

    /// <summary>
    /// Path of the log file for display.
    /// </summary>
    public String LogFilePath => AppLog.FilePath ?? String.Empty;

    /// <summary>
    /// Description and tag as other users on NMDC hubs see them, built from the fields on the page.
    /// </summary>
    public String IdentityPreview
    {
        get
        {
            // A version typed without a name is not sent, the same rule the client applies.
            String typedName = this._clientName.Trim().Replace(" ", String.Empty);
            String name = typedName.Length > 0 ? typedName : DcClient.DefaultClientName;
            String version = typedName.Length > 0 && this._clientVersion.Trim().Length > 0 ? this._clientVersion.Trim() : DcClient.ApplicationVersion;
            String tag = this._isMinimalTag ? $"<{name} V:{version}>" : $"<{name} V:{version},M:{(this.IsPreviewActive ? "A" : "P")},H:1/0/0,S:{this._uploadSlots}>";
            String shown = DcClient.CombineDescription(this._description, this._descriptionSuffix);
            return $"{this._nick.Trim()}: {shown}{tag}";
        }
    }

    /// <summary>
    /// Nick.
    /// </summary>
    public String Nick
    {
        get => this._nick;
        set => this.SetPreviewField(ref this._nick, value ?? String.Empty, nameof(this.Nick));
    }

    /// <summary>
    /// Description.
    /// </summary>
    public String Description
    {
        get => this._description;
        set => this.SetPreviewField(ref this._description, value ?? String.Empty, nameof(this.Description));
    }

    /// <summary>
    /// Text added after the description, any text the user wants.
    /// </summary>
    public String DescriptionSuffix
    {
        get => this._descriptionSuffix;
        set => this.SetPreviewField(ref this._descriptionSuffix, value ?? String.Empty, nameof(this.DescriptionSuffix));
    }

    /// <summary>
    /// E-mail.
    /// </summary>
    public String Email
    {
        get => this._email;
        set => this.SetProperty(ref this._email, value ?? String.Empty);
    }

    /// <summary>
    /// Client name sent to hubs and other clients. Empty sends the default name.
    /// </summary>
    public String ClientName
    {
        get => this._clientName;
        set => this.SetPreviewField(ref this._clientName, value ?? String.Empty, nameof(this.ClientName));
    }

    /// <summary>
    /// Client version sent together with the client name. Empty sends the version of this program.
    /// </summary>
    public String ClientVersion
    {
        get => this._clientVersion;
        set => this.SetPreviewField(ref this._clientVersion, value ?? String.Empty, nameof(this.ClientVersion));
    }

    /// <summary>
    /// Whether the minimal client tag is selected.
    /// </summary>
    public bool IsMinimalTag
    {
        get => this._isMinimalTag;
        set => this.SetPreviewField(ref this._isMinimalTag, value, nameof(this.IsMinimalTag));
    }

    /// <summary>
    /// Whether active mode is selected.
    /// </summary>
    public bool IsActiveMode
    {
        get => this._selectedMode == ConnectionMode.Active;
        set => this.SetMode(value, ConnectionMode.Active);
    }

    /// <summary>
    /// Whether passive mode is selected.
    /// </summary>
    public bool IsPassiveMode
    {
        get => this._selectedMode == ConnectionMode.Passive;
        set => this.SetMode(value, ConnectionMode.Passive);
    }

    /// <summary>
    /// Whether the mode Automatic is selected, in which the client asks the router to open the ports.
    /// </summary>
    public bool IsAutomaticMode
    {
        get => this._selectedMode == ConnectionMode.Automatic;
        set => this.SetMode(value, ConnectionMode.Automatic);
    }

    /// <summary>
    /// Selected connection mode.
    /// </summary>
    public ConnectionMode SelectedMode
    {
        get => this._selectedMode;
        set
        {
            if (this._selectedMode == value)
            {
                return;
            }
            this.SetPreviewField(ref this._selectedMode, value, nameof(this.SelectedMode));
            this.OnPropertyChanged(nameof(this.IsActiveMode));
            this.OnPropertyChanged(nameof(this.IsPassiveMode));
            this.OnPropertyChanged(nameof(this.IsAutomaticMode));
        }
    }

    /// <summary>
    /// What the last attempt to open the ports in the router gave, for the mode Automatic.
    /// </summary>
    public String PortMappingText
    {
        get
        {
            DcAvalonia.Core.Net.PortMapper mapper = this.Shell.Client.PortMapper;
            if (this.Shell.Client.Settings.ConnectionMode != ConnectionMode.Automatic)
            {
                return "The router is asked when the mode is Automatic and the settings are saved.";
            }
            if (mapper.IsMapped)
            {
                return $"The router forwards the ports to this computer ({mapper.Method}). Other clients can connect to you, as in active mode.";
            }
            return mapper.FailureReason.Length > 0 ? $"{mapper.FailureReason} The client works in passive mode." : "The router is being asked.";
        }
    }

    /// <summary>
    /// Sentence about the state of the DHT: whether it runs, how many nodes it knows and whether its UDP port can be reached.
    /// </summary>
    public String DhtStatusText
    {
        get
        {
            DcAvalonia.Core.Dht.DhtNetwork dht = this.Shell.Client.Dht;
            if (!dht.IsRunning)
            {
                return "DHT: off.";
            }
            String port = !dht.IsFirewallKnown ? "not checked yet" : dht.IsFirewalled ? "closed" : "open";
            return $"DHT: {dht.NodeCount} nodes, UDP port {dht.Port} {port}.";
        }
    }

    /// <summary>
    /// Method that contacts the DHT node typed in the node field at once and adds it to the list of nodes, which the client also
    /// keeps in the settings.
    /// </summary>
    private void OnAddDhtNode()
    {
        String text = this.DhtNodeInput.Trim();
        bool isAdded = this.Shell.Client.AddDhtNode(text);
        if (!isAdded)
        {
            this.Shell.ShowNotice($"\"{text}\" is not a DHT node. Write an IPv4 address and a port, for example 203.0.113.5:6250.", true);
            return;
        }
        this.DhtNodeInput = String.Empty;
        bool wasLoading = this._loading;
        this._loading = true;
        this.DhtNodesText = String.Join(Environment.NewLine, this.Shell.Client.Settings.DhtNodes);
        this._loading = wasLoading;
        String note = this.Shell.Client.Dht.IsRunning ? "It is contacted now." : "It is contacted when the DHT is on.";
        this.Shell.ShowNotice($"DHT node {text} added. {note}", false);
    }

    /// <summary>
    /// Whether the client takes part in the DHT.
    /// </summary>
    public bool UseDht
    {
        get => this._useDht;
        set => this.SetProperty(ref this._useDht, value);
    }

    /// <summary>
    /// UDP port of the DHT as typed.
    /// </summary>
    public String DhtPortText
    {
        get => this._dhtPortText;
        set => this.SetProperty(ref this._dhtPortText, value ?? String.Empty);
    }

    /// <summary>
    /// Address of a list of DHT nodes, as typed.
    /// </summary>
    public String DhtBootstrapUrl
    {
        get => this._dhtBootstrapUrl;
        set => this.SetProperty(ref this._dhtBootstrapUrl, value ?? String.Empty);
    }

    /// <summary>
    /// DHT nodes given by hand, one "address:port" per line.
    /// </summary>
    public String DhtNodesText
    {
        get => this._dhtNodesText;
        set => this.SetProperty(ref this._dhtNodesText, value ?? String.Empty);
    }

    /// <summary>
    /// Node typed in the field next to the Add button.
    /// </summary>
    public String DhtNodeInput
    {
        get => this._dhtNodeInput;
        set => this.SetProperty(ref this._dhtNodeInput, value ?? String.Empty);
    }

    /// <summary>
    /// Command to contact and add the typed DHT node.
    /// </summary>
    public RelayCommand OnAddDhtNodeCommand { get; }

    /// <summary>
    /// Whether the tag preview shows active mode: selected directly, or Automatic while the router forwards the ports.
    /// </summary>
    private bool IsPreviewActive => this._selectedMode == ConnectionMode.Active
        || (this._selectedMode == ConnectionMode.Automatic && this.Shell.Client.PortMapper.IsMapped);

    /// <summary>
    /// Method that selects a mode when its radio button was checked. The unchecked button of the old mode is ignored.
    /// </summary>
    private void SetMode(bool isChecked, ConnectionMode mode)
    {
        if (isChecked)
        {
            this.SelectedMode = mode;
        }
    }

    /// <summary>
    /// TCP port as typed.
    /// </summary>
    public String TcpPortText
    {
        get => this._tcpPortText;
        set => this.SetProperty(ref this._tcpPortText, value ?? String.Empty);
    }

    /// <summary>
    /// UDP port as typed.
    /// </summary>
    public String UdpPortText
    {
        get => this._udpPortText;
        set => this.SetProperty(ref this._udpPortText, value ?? String.Empty);
    }

    /// <summary>
    /// External IP address.
    /// </summary>
    public String ExternalIp
    {
        get => this._externalIp;
        set => this.SetProperty(ref this._externalIp, value ?? String.Empty);
    }

    /// <summary>
    /// Default NMDC encoding.
    /// </summary>
    public EncodingOption SelectedEncoding
    {
        get => this._selectedEncoding;
        set => this.SetProperty(ref this._selectedEncoding, value ?? EncodingOption.All[0]);
    }

    /// <summary>
    /// Download folder.
    /// </summary>
    public String DownloadDirectory
    {
        get => this._downloadDirectory;
        set
        {
            bool changed = this.SetProperty(ref this._downloadDirectory, value ?? String.Empty);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.DownloadFolderNote));
            this.OnPropertyChanged(nameof(this.IsDownloadFolderWarning));
        }
    }

    /// <summary>
    /// Text under the download folder that says who can read the files in it.
    /// </summary>
    public String DownloadFolderNote
    {
        get
        {
            String folder = this.DownloadDirectory.Trim();
            bool moved = folder.Length > 0 && folder != this.Shell.Client.Settings.DownloadDirectory;
            String movedText = moved ? " Files that are already downloaded stay in the old folder." : String.Empty;
            bool isPrivate = PlatformStorage.IsPrivateFolder(folder);
            if (isPrivate)
            {
                return $"Only this app can read this folder. Other apps and file managers cannot open it, and Android deletes it together with the app. Copy to… on the Downloads page copies files out. Browse picks a shared folder instead.{movedText}";
            }
            if (PlatformStorage.HasPrivateStorage)
            {
                return $"Other apps can read, copy and change files in this folder, and Android can add them to its media library. Secure delete cannot reach copies that other apps made. Default puts new downloads back into the private storage of the app.{movedText}";
            }
            return $"Programs that run under your user account can read files in this folder.{movedText}";
        }
    }

    /// <summary>
    /// Whether the download folder is readable by other apps on a system that offers private app storage.
    /// </summary>
    public bool IsDownloadFolderWarning
    {
        get
        {
            bool isPrivate = PlatformStorage.IsPrivateFolder(this.DownloadDirectory);
            return PlatformStorage.HasPrivateStorage && !isPrivate;
        }
    }

    /// <summary>
    /// Number of upload slots.
    /// </summary>
    public Int32 UploadSlots
    {
        get => this._uploadSlots;
        set => this.SetPreviewField(ref this._uploadSlots, value, nameof(this.UploadSlots));
    }

    /// <summary>
    /// Number of downloads at the same time.
    /// </summary>
    public Int32 MaxDownloads
    {
        get => this._maxDownloads;
        set => this.SetProperty(ref this._maxDownloads, value);
    }

    /// <summary>
    /// Number of users one file is downloaded from at the same time.
    /// </summary>
    public Int32 SourcesPerFile
    {
        get => this._sourcesPerFile;
        set => this.SetProperty(ref this._sourcesPerFile, value);
    }

    /// <summary>
    /// Whether file data is compressed during transfers.
    /// </summary>
    public bool CompressTransfers
    {
        get => this._compressTransfers;
        set => this.SetProperty(ref this._compressTransfers, value);
    }

    /// <summary>
    /// Whether an ADC hub that asks for it gets a bloom filter over the hashes of the shared files.
    /// </summary>
    public bool SendBloomFilter
    {
        get => this._sendBloomFilter;
        set => this.SetProperty(ref this._sendBloomFilter, value);
    }

    /// <summary>
    /// Whether the client opens hub addresses and magnet links from the command line, a second start, paste and drop.
    /// </summary>
    public bool AcceptLinks
    {
        get => this._acceptLinks;
        set => this.SetProperty(ref this._acceptLinks, value);
    }

    /// <summary>
    /// Whether hubs may define their own menu entries.
    /// </summary>
    public bool AllowHubUserCommands
    {
        get => this._allowHubUserCommands;
        set => this.SetProperty(ref this._allowHubUserCommands, value);
    }

    /// <summary>
    /// Whether private messages may go over a direct encrypted connection with the other client (the ADC extension CCPM).
    /// </summary>
    public bool AllowPeerChat
    {
        get => this._allowPeerChat;
        set => this.SetProperty(ref this._allowPeerChat, value);
    }

    /// <summary>
    /// Whether checked blocks of large files that are still downloading are offered to other users (partial file sharing).
    /// </summary>
    public bool SharePartialFiles
    {
        get => this._sharePartialFiles;
        set => this.SetProperty(ref this._sharePartialFiles, value);
    }

    /// <summary>
    /// Whether hubs may send groups of lines compressed with zlib.
    /// </summary>
    public bool AllowHubCompression
    {
        get => this._allowHubCompression;
        set => this.SetProperty(ref this._allowHubCompression, value);
    }

    /// <summary>
    /// Whether a direct connection is tried when both sides are in passive mode.
    /// </summary>
    public bool AllowNatTraversal
    {
        get => this._allowNatTraversal;
        set => this.SetProperty(ref this._allowNatTraversal, value);
    }

    /// <summary>
    /// Whether searches of passive users who announce NAT traversal are answered while this client is passive too.
    /// </summary>
    public bool AnswerPassiveSearchesWithNatTraversal
    {
        get => this._answerPassiveSearchesWithNatTraversal;
        set => this.SetProperty(ref this._answerPassiveSearchesWithNatTraversal, value);
    }

    /// <summary>
    /// Most results sent for one search of a user in active mode.
    /// </summary>
    public Int32 SearchResultsForActiveUsers
    {
        get => this._searchResultsForActiveUsers;
        set => this.SetProperty(ref this._searchResultsForActiveUsers, value);
    }

    /// <summary>
    /// Most results sent for one search of a user in passive mode.
    /// </summary>
    public Int32 SearchResultsForPassiveUsers
    {
        get => this._searchResultsForPassiveUsers;
        set => this.SetProperty(ref this._searchResultsForPassiveUsers, value);
    }

    /// <summary>
    /// Whether connections with other clients are encrypted with TLS.
    /// </summary>
    public bool EncryptPeerConnections
    {
        get => this._encryptPeerConnections;
        set => this.SetProperty(ref this._encryptPeerConnections, value);
    }

    /// <summary>
    /// Selected minimum log level.
    /// </summary>
    public LogLevelOption SelectedLogLevel
    {
        get => this._selectedLogLevel;
        set => this.SetProperty(ref this._selectedLogLevel, value ?? this.LogLevelOptions[1]);
    }

    /// <summary>
    /// Whether the log file is written.
    /// </summary>
    public bool WriteLogFile
    {
        get => this._writeLogFile;
        set => this.SetProperty(ref this._writeLogFile, value);
    }

    /// <summary>
    /// Whether hub events are logged.
    /// </summary>
    public bool LogHubs
    {
        get => this._logHubs;
        set => this.SetProperty(ref this._logHubs, value);
    }

    /// <summary>
    /// Whether chat messages are logged.
    /// </summary>
    public bool LogChat
    {
        get => this._logChat;
        set => this.SetProperty(ref this._logChat, value);
    }

    /// <summary>
    /// Whether protocol traffic is logged.
    /// </summary>
    public bool LogProtocol
    {
        get => this._logProtocol;
        set => this.SetProperty(ref this._logProtocol, value);
    }

    /// <summary>
    /// Whether peer connections are logged.
    /// </summary>
    public bool LogPeers
    {
        get => this._logPeers;
        set => this.SetProperty(ref this._logPeers, value);
    }

    /// <summary>
    /// Whether searches are logged.
    /// </summary>
    public bool LogSearches
    {
        get => this._logSearches;
        set => this.SetProperty(ref this._logSearches, value);
    }

    /// <summary>
    /// Whether share scanning and hashing are logged.
    /// </summary>
    public bool LogShare
    {
        get => this._logShare;
        set => this.SetProperty(ref this._logShare, value);
    }

    /// <summary>
    /// Whether transfers are logged.
    /// </summary>
    public bool LogTransfers
    {
        get => this._logTransfers;
        set => this.SetProperty(ref this._logTransfers, value);
    }

    /// <summary>
    /// Hub list addresses, one per line.
    /// </summary>
    public String HubListUrlsText
    {
        get => this._hubListUrlsText;
        set => this.SetProperty(ref this._hubListUrlsText, value ?? String.Empty);
    }

    private static readonly HashSet<String> _fieldNames =
    [
        nameof(Nick),
        nameof(Description),
        nameof(DescriptionSuffix),
        nameof(Email),
        nameof(IsMinimalTag),
        nameof(ClientName),
        nameof(ClientVersion),
        nameof(SelectedMode),
        nameof(TcpPortText),
        nameof(UdpPortText),
        nameof(ExternalIp),
        nameof(SelectedEncoding),
        nameof(DownloadDirectory),
        nameof(UploadSlots),
        nameof(MaxDownloads),
        nameof(SourcesPerFile),
        nameof(CompressTransfers),
        nameof(EncryptPeerConnections),
        nameof(AllowNatTraversal),
        nameof(AnswerPassiveSearchesWithNatTraversal),
        nameof(SearchResultsForActiveUsers),
        nameof(SearchResultsForPassiveUsers),
        nameof(AllowHubCompression),
        nameof(SendBloomFilter),
        nameof(AllowHubUserCommands),
        nameof(AcceptLinks),
        nameof(AllowPeerChat),
        nameof(SharePartialFiles),
        nameof(UseDht),
        nameof(DhtPortText),
        nameof(DhtBootstrapUrl),
        nameof(DhtNodesText),
        nameof(SelectedLogLevel),
        nameof(WriteLogFile),
        nameof(LogHubs),
        nameof(LogChat),
        nameof(LogProtocol),
        nameof(LogPeers),
        nameof(LogSearches),
        nameof(LogShare),
        nameof(LogTransfers),
        nameof(HubListUrlsText),
    ];
    private bool _loading;
    private bool _hasUnsavedChanges;
    private Int32 _selectedSectionIndex;
    private String _nick = String.Empty;
    private String _description = String.Empty;
    private String _descriptionSuffix = String.Empty;
    private String _email = String.Empty;
    private bool _isMinimalTag;
    private String _clientName = String.Empty;
    private String _clientVersion = String.Empty;
    private ConnectionMode _selectedMode = ConnectionMode.Automatic;
    private Int32 _selectedCombinedIndex;
    private String _tcpPortText = String.Empty;
    private String _udpPortText = String.Empty;
    private String _externalIp = String.Empty;
    private EncodingOption _selectedEncoding;
    private String _downloadDirectory = String.Empty;
    private Int32 _uploadSlots;
    private Int32 _maxDownloads;
    private Int32 _sourcesPerFile = 3;
    private bool _compressTransfers = true;
    private bool _encryptPeerConnections = true;
    private bool _allowNatTraversal = true;
    private bool _answerPassiveSearchesWithNatTraversal = true;
    private Int32 _searchResultsForActiveUsers = 10;
    private Int32 _searchResultsForPassiveUsers = 5;
    private bool _allowHubCompression = true;
    private bool _sendBloomFilter = true;
    private bool _allowHubUserCommands = true;
    private bool _allowPeerChat = true;
    private bool _sharePartialFiles = true;
    private bool _useDht;
    private String _dhtPortText = String.Empty;
    private String _dhtBootstrapUrl = String.Empty;
    private String _dhtNodesText = String.Empty;
    private String _dhtNodeInput = String.Empty;
    private bool _acceptLinks = true;
    private LogLevelOption _selectedLogLevel;
    private bool _writeLogFile;
    private bool _logHubs;
    private bool _logChat;
    private bool _logProtocol;
    private bool _logPeers;
    private bool _logSearches;
    private bool _logShare;
    private bool _logTransfers;
    private String _hubListUrlsText = String.Empty;
}
