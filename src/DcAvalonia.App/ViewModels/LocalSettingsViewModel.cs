using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that edits the settings that only concern this computer: theme, fonts, interface size, chat display, layout
/// and whether the upload history is recorded. Nothing here is sent to hubs. Every change applies and saves at once.
/// </summary>
public sealed class LocalSettingsViewModel : PageViewModel
{
    /// <summary>
    /// Index of the upload history section, used to open it from the uploads page.
    /// </summary>
    public const Int32 UploadHistorySection = 5;

    /// <summary>
    /// Index of the secure delete section.
    /// </summary>
    public const Int32 SecureDeleteSection = 6;

    /// <summary>
    /// Index of the country flags section.
    /// </summary>
    public const Int32 CountryFlagsSection = 7;

    /// <summary>
    /// Index of the access section.
    /// </summary>
    public const Int32 AccessSection = 8;

    /// <summary>
    /// Constructor that prepares the font lists and copies the current settings.
    /// </summary>
    public LocalSettingsViewModel(MainWindowViewModel shell) : base(shell, "Settings", "IconPalette", false)
    {
        this.UiFonts = FontOption.CreateList("Default (Inter)");
        this.ChatFonts = FontOption.CreateList("Same as the interface");
        this._selectedUiFont = this.UiFonts[0];
        this._selectedChatFont = this.ChatFonts[0];
        this.OnResetAccentCommand = new(this.OnResetAccent);
        this.OnRearrangeCommand = new(this.OnRearrange);
        this.OnResetLayoutCommand = new(this.OnResetLayout);
        this.OnResetSizeCommand = new(this.OnResetSize);
        this.OnDeleteHistoryCommand = new(this.OnDeleteHistory);
        this.OnConfirmDeleteCommand = new(this.OnConfirmDelete);
        this.OnCancelDeleteCommand = new(this.OnCancelDelete);
        this.OnWipeDownloadsCommand = new(this.OnWipeDownloads);
        this.OnLoadCountryDatabaseCommand = new(this.OnLoadCountryDatabaseAsync);
        this.OnUseBuiltInCountryDatabaseCommand = new(this.OnUseBuiltInCountryDatabaseAsync);
        this.OnClearRefusalsCommand = new(this.OnClearRefusals);
        this.OnSaveCommand = new(this.OnSave);
        this.OnDiscardCommand = new(this.OnDiscard);
        GeoService.Changed += this.OnGeoChanged;
        shell.Client.Access.Changed += this.OnAccessChanged;
        this.LoadFromSettings();
        this.RefreshAccessLists();
    }

    /// <summary>
    /// Method that reloads the fields when the page is shown, since keyboard shortcuts can change the interface size.
    /// Fields with changes that are not saved yet are kept as they are.
    /// </summary>
    public override void OnActivated()
    {
        base.OnActivated();
        if (!this.HasUnsavedChanges)
        {
            this.LoadFromSettings();
        }
        this.RefreshAccessLists();
    }

    /// <summary>
    /// Method that copies the settings into the fields without applying them again.
    /// </summary>
    private void LoadFromSettings()
    {
        AppSettings settings = this.Shell.Client.Settings;
        this._loading = true;
        this.Theme = settings.Theme;
        this.ControlStyle = settings.ControlStyle;
        this.AccentColor = settings.AccentColor;
        this.IsCompact = settings.Density == "Compact";
        this.UiScale = settings.UiScale;
        this.ChatFontSize = settings.ChatFontSize;
        this.SelectedUiFont = FontOption.Find(this.UiFonts, settings.UiFont);
        this.SelectedChatFont = FontOption.Find(this.ChatFonts, settings.ChatFont);
        this.ChatShowConnectionStatus = settings.ChatShowConnectionStatus;
        this.ChatShowHubMessages = settings.ChatShowHubMessages;
        this.ChatShowEncodingNotices = settings.ChatShowEncodingNotices;
        this.ShowJoinsAndParts = settings.ShowJoinsAndParts;
        this.ShowCountryFlags = settings.ShowCountryFlags;
        this.KeepUploadHistory = settings.KeepUploadHistory;
        this.UploadHistoryDays = settings.UploadHistoryDays;
        this.WipePasses = settings.WipePasses;
        this._allowedUsersOnly = settings.AllowedUsersOnly;
        this.OnPropertyChanged(nameof(this.IsEveryoneMode));
        this.OnPropertyChanged(nameof(this.IsAllowedOnlyMode));
        this._loading = false;
        this.OnPropertyChanged(nameof(this.HistoryFileText));
    }

    /// <summary>
    /// Method that drops the changes that are not saved: the fields and the look of the window go back to the settings of the client.
    /// </summary>
    private void OnDiscard()
    {
        this.LoadFromSettings();
        ThemeService.Apply(this.Shell.Client.Settings);
        this.HasUnsavedChanges = false;
    }

    /// <summary>
    /// Method that copies the changed values into the settings of the client, puts them into effect and writes the settings file.
    /// </summary>
    private void OnSave()
    {
        // Without a change the separate settings object holds nothing to copy.
        if (!this.HasUnsavedChanges)
        {
            return;
        }
        AppSettings settings = this.Shell.Client.Settings;
        CopyLocalSettings(this._pending, settings);
        ThemeService.Apply(settings);
        GeoService.SetEnabled(settings.ShowCountryFlags);
        this.Shell.Client.SaveSettings();
        this.HasUnsavedChanges = false;
    }

    /// <summary>
    /// Method that copies the settings this page edits from one settings object to another.
    /// </summary>
    private static void CopyLocalSettings(AppSettings source, AppSettings target)
    {
        target.Theme = source.Theme;
        target.ControlStyle = source.ControlStyle;
        target.AccentColor = source.AccentColor;
        target.Density = source.Density;
        target.UiScale = source.UiScale;
        target.ChatFontSize = source.ChatFontSize;
        target.UiFont = source.UiFont;
        target.ChatFont = source.ChatFont;
        target.ChatShowConnectionStatus = source.ChatShowConnectionStatus;
        target.ChatShowHubMessages = source.ChatShowHubMessages;
        target.ChatShowEncodingNotices = source.ChatShowEncodingNotices;
        target.ShowJoinsAndParts = source.ShowJoinsAndParts;
        target.ShowCountryFlags = source.ShowCountryFlags;
        target.KeepUploadHistory = source.KeepUploadHistory;
        target.UploadHistoryDays = source.UploadHistoryDays;
        target.WipePasses = source.WipePasses;
    }

    /// <summary>
    /// Method that collects the fields in a separate settings object and shows its look in the window at once, as a preview.
    /// The settings of the client stay unchanged until the user presses Save, so nothing else in the client stores
    /// or uses a value that was not saved.
    /// </summary>
    private void ApplyChanges()
    {
        if (this._loading)
        {
            return;
        }
        AppSettings settings = this._pending;
        settings.Theme = this._theme;
        settings.ControlStyle = this._controlStyle;
        settings.AccentColor = this._accentColor.Trim();
        settings.Density = this._isCompact ? "Compact" : "Comfortable";
        settings.UiScale = Math.Clamp(this._uiScale, 0.5, 2);
        settings.ChatFontSize = Math.Clamp(this._chatFontSize, 9, 24);
        settings.UiFont = this._selectedUiFont.Name;
        settings.ChatFont = this._selectedChatFont.Name;
        settings.ChatShowConnectionStatus = this._chatShowConnectionStatus;
        settings.ChatShowHubMessages = this._chatShowHubMessages;
        settings.ChatShowEncodingNotices = this._chatShowEncodingNotices;
        settings.ShowJoinsAndParts = this._showJoinsAndParts;
        settings.ShowCountryFlags = this._showCountryFlags;
        settings.KeepUploadHistory = this._keepUploadHistory;
        settings.UploadHistoryDays = Math.Clamp(this._uploadHistoryDays, 0, 3650);
        settings.WipePasses = Math.Clamp(this._wipePasses, SecureDelete.MinimumPasses, SecureDelete.MaximumPasses);
        ThemeService.Apply(settings);
        this.HasUnsavedChanges = true;
    }

    /// <summary>
    /// Method that asks for confirmation before the upload history is deleted.
    /// </summary>
    private void OnDeleteHistory()
    {
        this.IsConfirmingDelete = true;
    }

    /// <summary>
    /// Method that deletes the upload history files.
    /// </summary>
    private void OnConfirmDelete()
    {
        this.IsConfirmingDelete = false;
        this.Shell.DeleteUploadHistory();
        this.OnPropertyChanged(nameof(this.HistoryFileText));
    }

    /// <summary>
    /// Method that hides the delete confirmation.
    /// </summary>
    private void OnCancelDelete()
    {
        this.IsConfirmingDelete = false;
    }

    /// <summary>
    /// Method that sets the default number of overwrites when one of the three choices is checked.
    /// </summary>
    private void SetWipePasses(bool isChecked, Int32 passes)
    {
        if (!isChecked)
        {
            return;
        }
        this.WipePasses = passes;
    }

    /// <summary>
    /// Method that asks for a country database file and uses it instead of the built-in one.
    /// </summary>
    private async Task OnLoadCountryDatabaseAsync()
    {
        try
        {
            IStorageFile? file = await StorageService.PickFileAsync("Country database", "MaxMind DB files", ["*.mmdb"]);
            if (file == null)
            {
                return;
            }
            await using Stream stream = await file.OpenReadAsync();
            String? error = await GeoService.LoadFileAsync(stream);
            if (error != null)
            {
                this.Shell.ShowNotice(error, true);
                return;
            }
            this.Shell.ShowNotice($"Using {GeoService.DatabaseText}", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Loading the country database failed", exception);
            this.Shell.ShowNotice($"Loading the country database failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that removes the loaded country database file and goes back to the built-in one.
    /// </summary>
    private async Task OnUseBuiltInCountryDatabaseAsync()
    {
        await GeoService.UseBuiltInAsync();
        this.Shell.ShowNotice("The built-in country database is in use again.", false);
    }

    /// <summary>
    /// Method that switches between the two access modes when one of the two choices is checked.
    /// </summary>
    private void SetAccessMode(bool isChecked, bool allowedOnly)
    {
        if (!isChecked || this._loading || this._allowedUsersOnly == allowedOnly)
        {
            return;
        }
        this._allowedUsersOnly = allowedOnly;
        this.OnPropertyChanged(nameof(this.IsEveryoneMode));
        this.OnPropertyChanged(nameof(this.IsAllowedOnlyMode));
        this.Shell.SetAllowedUsersOnly(allowedOnly);
    }

    /// <summary>
    /// Method that refreshes the access lists when they changed. Refused requests raise it on a network thread.
    /// </summary>
    private void OnAccessChanged(Object? sender, EventArgs args)
    {
        UiDispatcher.Post(this.RefreshAccessLists);
    }

    /// <summary>
    /// Method that fills the allowed, blocked, blocked file and refused request lists.
    /// </summary>
    private void RefreshAccessLists()
    {
        AccessList access = this.Shell.Client.Access;
        this.AllowedUsers.Clear();
        foreach (AccessEntry entry in access.GetAllowed())
        {
            this.AllowedUsers.Add(new AccessEntryRowViewModel(entry, this.Shell.RemoveAccessEntry));
        }
        this.BlockedUsers.Clear();
        foreach (AccessEntry entry in access.GetBlocked())
        {
            this.BlockedUsers.Add(new AccessEntryRowViewModel(entry, this.Shell.RemoveAccessEntry));
        }
        this.BlockedFiles.Clear();
        foreach (BlockedFile file in access.GetBlockedFiles())
        {
            this.BlockedFiles.Add(new BlockedFileRowViewModel(file, access.AllowFile));
        }
        this.Refusals.Clear();
        foreach (RefusedRequest request in access.GetRefusals())
        {
            this.Refusals.Add(new RefusedRequestRowViewModel(request, this.AllowRefusedUser, this.BlockRefusedUser));
        }
        this.OnPropertyChanged(nameof(this.HasAllowedUsers));
        this.OnPropertyChanged(nameof(this.HasBlockedUsers));
        this.OnPropertyChanged(nameof(this.HasBlockedFiles));
        this.OnPropertyChanged(nameof(this.HasRefusals));
    }

    /// <summary>
    /// Method that puts the user of a refused request on the allowed list.
    /// </summary>
    private void AllowRefusedUser(RefusedRequest request)
    {
        this.Shell.AllowUser(AccessEntries.FromRefusal(request));
    }

    /// <summary>
    /// Method that asks how the user of a refused request is blocked.
    /// </summary>
    private void BlockRefusedUser(RefusedRequest request)
    {
        this.Shell.OpenBlockDialog(AccessEntries.FromRefusal(request));
    }

    /// <summary>
    /// Method that forgets the refused requests.
    /// </summary>
    private void OnClearRefusals()
    {
        this.Shell.Client.Access.ClearRefusals();
    }

    /// <summary>
    /// Method that refreshes the database description when another database is in use.
    /// </summary>
    private void OnGeoChanged(Object? sender, EventArgs args)
    {
        this.OnPropertyChanged(nameof(this.CountryDatabaseText));
        this.OnPropertyChanged(nameof(this.IsCountryDatabaseLoadedFile));
    }

    /// <summary>
    /// Method that offers to overwrite and delete everything in the download folder.
    /// </summary>
    private void OnWipeDownloads()
    {
        this.Shell.OpenWipeDownloadFolder();
    }

    /// <summary>
    /// Method that clears the custom accent color, so the theme accent is used.
    /// </summary>
    private void OnResetAccent()
    {
        this.AccentColor = String.Empty;
    }

    /// <summary>
    /// Method that turns on rearrange mode.
    /// </summary>
    private void OnRearrange()
    {
        this.Shell.IsRearranging = true;
    }

    /// <summary>
    /// Method that restores the default layout.
    /// </summary>
    private void OnResetLayout()
    {
        this.Shell.OnResetLayoutCommand.Execute(null);
    }

    /// <summary>
    /// Method that sets the interface size back to 100 percent.
    /// </summary>
    private void OnResetSize()
    {
        this.UiScale = 1;
    }

    /// <summary>
    /// Command to use the accent color of the theme.
    /// </summary>
    public RelayCommand OnResetAccentCommand { get; }

    /// <summary>
    /// Command to turn on rearrange mode.
    /// </summary>
    public RelayCommand OnRearrangeCommand { get; }

    /// <summary>
    /// Command to restore the default layout.
    /// </summary>
    public RelayCommand OnResetLayoutCommand { get; }

    /// <summary>
    /// Command to set the interface size to 100 percent.
    /// </summary>
    public RelayCommand OnResetSizeCommand { get; }

    /// <summary>
    /// Command to ask for confirmation before deleting the upload history.
    /// </summary>
    public RelayCommand OnDeleteHistoryCommand { get; }

    /// <summary>
    /// Command to delete the upload history files.
    /// </summary>
    public RelayCommand OnConfirmDeleteCommand { get; }

    /// <summary>
    /// Command to keep the upload history.
    /// </summary>
    public RelayCommand OnCancelDeleteCommand { get; }

    /// <summary>
    /// Command to overwrite and delete everything in the download folder.
    /// </summary>
    public RelayCommand OnWipeDownloadsCommand { get; }

    /// <summary>
    /// Command to forget the refused requests.
    /// </summary>
    public RelayCommand OnClearRefusalsCommand { get; }

    /// <summary>
    /// Command to write the settings of this page to the settings file.
    /// </summary>
    public RelayCommand OnSaveCommand { get; }

    /// <summary>
    /// Command to go back to the state of the last Save.
    /// </summary>
    public RelayCommand OnDiscardCommand { get; }

    /// <summary>
    /// Whether a setting of this page differs from the saved state.
    /// </summary>
    public bool HasUnsavedChanges
    {
        get => this._hasUnsavedChanges;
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
    public String SaveStateText => this._hasUnsavedChanges ? "You have unsaved changes. The look is shown as a preview. Save keeps the changes and puts all of them into effect." : "All changes are saved.";

    /// <summary>
    /// Command to load a country database file.
    /// </summary>
    public AsyncRelayCommand OnLoadCountryDatabaseCommand { get; }

    /// <summary>
    /// Command to go back to the built-in country database.
    /// </summary>
    public AsyncRelayCommand OnUseBuiltInCountryDatabaseCommand { get; }

    /// <summary>
    /// Number of random overwrites the delete dialog starts with, from 1 to 3.
    /// </summary>
    public Int32 WipePasses
    {
        get => this._wipePasses;
        set
        {
            bool changed = this.SetProperty(ref this._wipePasses, Math.Clamp(value, SecureDelete.MinimumPasses, SecureDelete.MaximumPasses));
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.IsWipeOnePass));
            this.OnPropertyChanged(nameof(this.IsWipeTwoPasses));
            this.OnPropertyChanged(nameof(this.IsWipeThreePasses));
            this.ApplyChanges();
        }
    }

    /// <summary>
    /// Whether one overwrite is the default.
    /// </summary>
    public bool IsWipeOnePass
    {
        get => this._wipePasses == 1;
        set => this.SetWipePasses(value, 1);
    }

    /// <summary>
    /// Whether two overwrites are the default.
    /// </summary>
    public bool IsWipeTwoPasses
    {
        get => this._wipePasses == 2;
        set => this.SetWipePasses(value, 2);
    }

    /// <summary>
    /// Whether three overwrites are the default.
    /// </summary>
    public bool IsWipeThreePasses
    {
        get => this._wipePasses == 3;
        set => this.SetWipePasses(value, 3);
    }

    /// <summary>
    /// Sections in the section list.
    /// </summary>
    public IReadOnlyList<SettingsSection> Sections { get; } =
    [
        new SettingsSection("Theme", "IconPalette"),
        new SettingsSection("Size", "IconSize"),
        new SettingsSection("Fonts", "IconFont"),
        new SettingsSection("Hub chat", "IconChat"),
        new SettingsSection("Layout", "IconLayout"),
        new SettingsSection("Upload history", "IconUpload"),
        new SettingsSection("Secure delete", "IconTrash"),
        new SettingsSection("Country flags", "IconFlag"),
        new SettingsSection("Access", "IconShield"),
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
    /// Names of the control styles.
    /// </summary>
    public IReadOnlyList<String> ControlStyles { get; } = ControlStyleService.Names;

    /// <summary>
    /// Control style chosen for the next start.
    /// </summary>
    public String ControlStyle
    {
        get => this._controlStyle;
        set
        {
            bool changed = this.SetProperty(ref this._controlStyle, value ?? ControlStyleService.Fluent);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.ControlStyleNotice));
            this.ApplyChanges();
        }
    }

    /// <summary>
    /// Text under the control style selector. It says when a restart is needed.
    /// </summary>
    public String ControlStyleNotice
    {
        get
        {
            if (this._controlStyle != ControlStyleService.Current)
            {
                return $"{this._controlStyle} is used after the client is closed and started again.";
            }
            return "Fluent comes with Avalonia. SukiUI gives rounder controls with soft shadows. Aero copies the look of Windows 7.";
        }
    }

    /// <summary>
    /// Names of the available themes.
    /// </summary>
    public IReadOnlyList<String> ThemeNames { get; } = ThemeService.Themes
        .Select(theme => theme.Name)
        .ToList();

    /// <summary>
    /// Fonts offered for the interface.
    /// </summary>
    public List<FontOption> UiFonts { get; }

    /// <summary>
    /// Fonts offered for the chat text.
    /// </summary>
    public List<FontOption> ChatFonts { get; }

    /// <summary>
    /// Text with several scripts that shows whether the chosen fonts cover them.
    /// </summary>
    public String FontSample => "Россия · Ångström, Grüße, façade, São Paulo, Łódź · Ελληνικά · 日本語 · 0123456789";

    /// <summary>
    /// Selected theme name.
    /// </summary>
    public String Theme
    {
        get => this._theme;
        set
        {
            bool changed = this.SetProperty(ref this._theme, value ?? "Dark");
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Custom accent color as #RRGGBB, or empty for the theme accent.
    /// </summary>
    public String AccentColor
    {
        get => this._accentColor;
        set
        {
            bool changed = this.SetProperty(ref this._accentColor, value ?? String.Empty);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Whether compact density is selected.
    /// </summary>
    public bool IsCompact
    {
        get => this._isCompact;
        set
        {
            bool changed = this.SetProperty(ref this._isCompact, value);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Size of the whole interface, from 0.5 to 2.
    /// </summary>
    public Double UiScale
    {
        get => this._uiScale;
        set
        {
            Double rounded = Math.Round(Math.Clamp(value, 0.5, 2), 2);
            bool changed = this.SetProperty(ref this._uiScale, rounded);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.UiScaleText));
            this.ApplyChanges();
        }
    }

    /// <summary>
    /// Interface size as a percentage.
    /// </summary>
    public String UiScaleText => $"{(this._uiScale * 100).ToString("0", CultureInfo.InvariantCulture)} %";

    /// <summary>
    /// Chat font size.
    /// </summary>
    public Double ChatFontSize
    {
        get => this._chatFontSize;
        set
        {
            bool changed = this.SetProperty(ref this._chatFontSize, value);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Selected interface font.
    /// </summary>
    public FontOption SelectedUiFont
    {
        get => this._selectedUiFont;
        set
        {
            bool changed = this.SetProperty(ref this._selectedUiFont, value ?? this.UiFonts[0]);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Selected chat font.
    /// </summary>
    public FontOption SelectedChatFont
    {
        get => this._selectedChatFont;
        set
        {
            bool changed = this.SetProperty(ref this._selectedChatFont, value ?? this.ChatFonts[0]);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Whether connection status lines are shown in hub chat.
    /// </summary>
    public bool ChatShowConnectionStatus
    {
        get => this._chatShowConnectionStatus;
        set
        {
            bool changed = this.SetProperty(ref this._chatShowConnectionStatus, value);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Whether messages from the hub are shown in hub chat.
    /// </summary>
    public bool ChatShowHubMessages
    {
        get => this._chatShowHubMessages;
        set
        {
            bool changed = this.SetProperty(ref this._chatShowHubMessages, value);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Whether encoding notices are shown in hub chat.
    /// </summary>
    public bool ChatShowEncodingNotices
    {
        get => this._chatShowEncodingNotices;
        set
        {
            bool changed = this.SetProperty(ref this._chatShowEncodingNotices, value);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Whether users joining and leaving are shown in hub chat.
    /// </summary>
    public bool ShowJoinsAndParts
    {
        get => this._showJoinsAndParts;
        set
        {
            bool changed = this.SetProperty(ref this._showJoinsAndParts, value);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Whether everyone except blocked users may browse and download.
    /// </summary>
    public bool IsEveryoneMode
    {
        get => !this._allowedUsersOnly;
        set => this.SetAccessMode(value, false);
    }

    /// <summary>
    /// Whether only allowed users may browse and download.
    /// </summary>
    public bool IsAllowedOnlyMode
    {
        get => this._allowedUsersOnly;
        set => this.SetAccessMode(value, true);
    }

    /// <summary>
    /// Users on the allowed list.
    /// </summary>
    public ObservableCollection<AccessEntryRowViewModel> AllowedUsers { get; } = [];

    /// <summary>
    /// Users on the blocked list.
    /// </summary>
    public ObservableCollection<AccessEntryRowViewModel> BlockedUsers { get; } = [];

    /// <summary>
    /// Files blocked for a user until the app closes.
    /// </summary>
    public ObservableCollection<BlockedFileRowViewModel> BlockedFiles { get; } = [];

    /// <summary>
    /// Last refused request of each user since the app started.
    /// </summary>
    public ObservableCollection<RefusedRequestRowViewModel> Refusals { get; } = [];

    /// <summary>
    /// Whether the allowed list has entries.
    /// </summary>
    public bool HasAllowedUsers => this.AllowedUsers.Count > 0;

    /// <summary>
    /// Whether the blocked list has entries.
    /// </summary>
    public bool HasBlockedUsers => this.BlockedUsers.Count > 0;

    /// <summary>
    /// Whether files are blocked.
    /// </summary>
    public bool HasBlockedFiles => this.BlockedFiles.Count > 0;

    /// <summary>
    /// Whether requests were refused.
    /// </summary>
    public bool HasRefusals => this.Refusals.Count > 0;

    /// <summary>
    /// Whether a country flag is shown to the right of nicks in the user list.
    /// </summary>
    public bool ShowCountryFlags
    {
        get => this._showCountryFlags;
        set
        {
            bool changed = this.SetProperty(ref this._showCountryFlags, value);
            if (!changed || this._loading)
            {
                return;
            }
            this.ApplyChanges();
        }
    }

    /// <summary>
    /// Description of the country database in use.
    /// </summary>
    public String CountryDatabaseText => GeoService.DatabaseText;

    /// <summary>
    /// Whether a country database file loaded by the user is in use.
    /// </summary>
    public bool IsCountryDatabaseLoadedFile => GeoService.IsLoadedFile;

    /// <summary>
    /// Whether uploads are recorded in the upload history.
    /// </summary>
    public bool KeepUploadHistory
    {
        get => this._keepUploadHistory;
        set
        {
            bool changed = this.SetProperty(ref this._keepUploadHistory, value);
            if (changed)
            {
                this.ApplyChanges();
            }
        }
    }

    /// <summary>
    /// Number of days entries are kept. Zero keeps them until they are deleted.
    /// </summary>
    public Decimal UploadHistoryDays
    {
        get => this._uploadHistoryDays;
        set
        {
            bool changed = this.SetProperty(ref this._uploadHistoryDays, Math.Clamp((Int32)value, 0, 3650));
            if (!changed || this._loading)
            {
                return;
            }
            this.ApplyChanges();
            this.Shell.Client.PruneUploadHistory();
            this.OnPropertyChanged(nameof(this.HistoryFileText));
        }
    }

    /// <summary>
    /// Where the history file is and whether it exists.
    /// </summary>
    public String HistoryFileText
    {
        get
        {
            UploadHistory history = this.Shell.Client.UploadHistory;
            bool hasFile = history.HasFile;
            return hasFile ? $"History file: {history.FilePath}" : "No history file exists on this computer.";
        }
    }

    /// <summary>
    /// Whether the delete confirmation is shown.
    /// </summary>
    public bool IsConfirmingDelete
    {
        get => this._isConfirmingDelete;
        private set => this.SetProperty(ref this._isConfirmingDelete, value);
    }

    private readonly AppSettings _pending = new();
    private bool _hasUnsavedChanges;
    private bool _loading;
    private bool _keepUploadHistory;
    private bool _showCountryFlags;
    private bool _allowedUsersOnly;
    private Int32 _uploadHistoryDays = 30;
    private bool _isConfirmingDelete;
    private Int32 _wipePasses = SecureDelete.DefaultPasses;
    private Int32 _selectedSectionIndex;
    private String _theme = "Dark";
    private String _controlStyle = ControlStyleService.Fluent;
    private String _accentColor = String.Empty;
    private bool _isCompact;
    private Double _uiScale = 1;
    private Double _chatFontSize = 13;
    private FontOption _selectedUiFont;
    private FontOption _selectedChatFont;
    private bool _chatShowConnectionStatus;
    private bool _chatShowHubMessages;
    private bool _chatShowEncodingNotices;
    private bool _showJoinsAndParts;
}
