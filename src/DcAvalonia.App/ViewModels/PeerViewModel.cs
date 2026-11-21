using Avalonia.Media.Imaging;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Geo;
using DcAvalonia.Core.Hubs;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one user in the peer list of a hub.
/// </summary>
public sealed class PeerViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that copies the user data.
    /// </summary>
    public PeerViewModel(HubUser user)
    {
        this.User = user;
        this.Key = user.Key;
        this.Update(user);
    }

    /// <summary>
    /// Method that copies changed user data and raises property changes.
    /// </summary>
    public void Update(HubUser user)
    {
        this.User = user;
        this.SetProperty(ref this._nick, user.Nick, nameof(this.Nick));
        this.SetProperty(ref this._shareSize, user.ShareSize, nameof(this.ShareSize));
        this.SetProperty(ref this._description, user.Description, nameof(this.Description));
        this.SetProperty(ref this._client, user.Client, nameof(this.Client));
        this.SetProperty(ref this._email, user.Email, nameof(this.Email));
        this.SetProperty(ref this._slots, user.Slots, nameof(this.Slots));
        this.SetProperty(ref this._isOperator, user.IsOperator, nameof(this.IsOperator));
        this.SetProperty(ref this._isActive, user.IsActive, nameof(this.IsActive));
        this.SetProperty(ref this._isAway, user.IsAway, nameof(this.IsAway));
        this.SetProperty(ref this._isBot, user.IsBot, nameof(this.IsBot));
        bool slotsChanged = this.SetProperty(ref this._freeSlots, user.FreeSlots, nameof(this.FreeSlots));
        if (slotsChanged)
        {
            this.OnPropertyChanged(nameof(this.AreSlotsFull));
        }
        this.OnPropertyChanged(nameof(this.ShareText));
        this.OnPropertyChanged(nameof(this.ModeText));
        this.OnPropertyChanged(nameof(this.ModeTip));
        this.OnPropertyChanged(nameof(this.PresenceTip));
        this.OnPropertyChanged(nameof(this.IsSelf));
        this.OnPropertyChanged(nameof(this.SortKey));
        bool ipChanged = this._ip != user.KnownAddress;
        this._ip = user.KnownAddress;
        if (ipChanged)
        {
            this.UpdateCountry();
        }
    }

    /// <summary>
    /// Method that sets the blocked marker and the allowed marker, which shows only when only allowed users may download.
    /// </summary>
    public void SetAccess(bool isBlocked, bool showAllowed)
    {
        this.SetProperty(ref this._isBlocked, isBlocked, nameof(this.IsBlocked));
        this.SetProperty(ref this._showAllowed, showAllowed, nameof(this.ShowAllowed));
    }

    /// <summary>
    /// Method that sets the markers of running transfers with this user.
    /// </summary>
    public void SetTransfers(bool isDownloadingFromYou, bool isUploadingToYou)
    {
        this.SetProperty(ref this._isDownloadingFromYou, isDownloadingFromYou, nameof(this.IsDownloadingFromYou));
        this.SetProperty(ref this._isUploadingToYou, isUploadingToYou, nameof(this.IsUploadingToYou));
    }

    /// <summary>
    /// Method that looks up the country of the IP address and picks its flag.
    /// </summary>
    public void UpdateCountry()
    {
        this.OnPropertyChanged(nameof(this.ShowFlagSlot));
        CountryInfo? country = GeoService.Find(this._ip);
        Bitmap? flag = country == null ? null : FlagImages.Get(country.Code);
        this.SetProperty(ref this._countryName, country?.Name ?? String.Empty, nameof(this.CountryName));
        bool changed = this.SetProperty(ref this._flag, flag, nameof(this.Flag));
        if (changed)
        {
            this.OnPropertyChanged(nameof(this.HasFlag));
        }
    }

    /// <summary>
    /// The user as the hub reports it.
    /// </summary>
    public HubUser User { get; private set; }

    /// <summary>
    /// Key of the user inside the hub.
    /// </summary>
    public String Key { get; }

    /// <summary>
    /// Nick.
    /// </summary>
    public String Nick => this._nick;

    /// <summary>
    /// Shared bytes, used for sorting.
    /// </summary>
    public Int64 ShareSize => this._shareSize;

    /// <summary>
    /// Shared bytes for display.
    /// </summary>
    public String ShareText => ByteSize.Format(this._shareSize);

    /// <summary>
    /// Description.
    /// </summary>
    public String Description => this._description;

    /// <summary>
    /// Client name and version.
    /// </summary>
    public String Client => this._client;

    /// <summary>
    /// E-mail.
    /// </summary>
    public String Email => this._email;

    /// <summary>
    /// Number of upload slots.
    /// </summary>
    public Int32 Slots => this._slots;

    /// <summary>
    /// Whether the user is an operator.
    /// </summary>
    public bool IsOperator => this._isOperator;

    /// <summary>
    /// Whether the user accepts incoming connections.
    /// </summary>
    public bool IsActive => this._isActive;

    /// <summary>
    /// Whether the user is away.
    /// </summary>
    public bool IsAway => this._isAway;

    /// <summary>
    /// Whether the user is a bot.
    /// </summary>
    public bool IsBot => this._isBot;

    /// <summary>
    /// Connection mode for display.
    /// </summary>
    public String ModeText => this._isActive ? "Active" : "Passive";

    /// <summary>
    /// Whether the user is this client.
    /// </summary>
    public bool IsSelf => this.User.IsSelf;

    /// <summary>
    /// Number of free upload slots the user reports, or -1 when the hub does not say. ADC hubs send it, NMDC hubs do not.
    /// </summary>
    public Int32 FreeSlots => this._freeSlots;

    /// <summary>
    /// Whether all upload slots of the user are in use, so a download from the user waits.
    /// </summary>
    public bool AreSlotsFull => this._freeSlots == 0 && !this._isBot;

    /// <summary>
    /// Whether the user downloads from you now.
    /// </summary>
    public bool IsDownloadingFromYou => this._isDownloadingFromYou;

    /// <summary>
    /// Whether you download from the user now.
    /// </summary>
    public bool IsUploadingToYou => this._isUploadingToYou;

    /// <summary>
    /// Tooltip of the connection mode icon.
    /// </summary>
    public String ModeTip => this._isActive ? "Active: accepts direct connections" : "Passive: you can download from this user only while you are in active mode";

    /// <summary>
    /// Tooltip of the presence dot.
    /// </summary>
    public String PresenceTip => this._isAway ? "Away" : "Present";

    /// <summary>
    /// Whether the place for the flag is kept, which holds while flags are on, so the indicators line up.
    /// </summary>
    public bool ShowFlagSlot => GeoService.IsEnabled;

    /// <summary>
    /// Whether the user is blocked from the share.
    /// </summary>
    public bool IsBlocked => this._isBlocked;

    /// <summary>
    /// Whether the allowed marker shows.
    /// </summary>
    public bool ShowAllowed => this._showAllowed;

    /// <summary>
    /// Flag of the country of the IP address, or null when it is unknown or flags are off.
    /// </summary>
    public Bitmap? Flag => this._flag;

    /// <summary>
    /// Whether a flag is shown.
    /// </summary>
    public bool HasFlag => this._flag != null;

    /// <summary>
    /// English name of the country of the IP address.
    /// </summary>
    public String CountryName => this._countryName;

    /// <summary>
    /// Key that sorts operators first and then by nick.
    /// </summary>
    public String SortKey => $"{(this._isOperator ? "0" : "1")}{this._nick.ToLowerInvariant()}";

    private String _nick = String.Empty;
    private String _ip = String.Empty;
    private String _countryName = String.Empty;
    private Bitmap? _flag;
    private bool _isBlocked;
    private bool _isDownloadingFromYou;
    private bool _isUploadingToYou;
    private Int32 _freeSlots = -1;
    private bool _showAllowed;
    private Int64 _shareSize;
    private String _description = String.Empty;
    private String _client = String.Empty;
    private String _email = String.Empty;
    private Int32 _slots;
    private bool _isOperator;
    private bool _isActive;
    private bool _isAway;
    private bool _isBot;
}
