using CommunityToolkit.Mvvm.Input;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Enum that lists the connection dot states a sidebar entry can show.
/// </summary>
public enum PageStatus
{
    /// <summary>
    /// No dot.
    /// </summary>
    None,

    /// <summary>
    /// Green dot.
    /// </summary>
    Online,

    /// <summary>
    /// Amber dot.
    /// </summary>
    Connecting,

    /// <summary>
    /// Gray dot.
    /// </summary>
    Offline,

    /// <summary>
    /// What the page waited for failed, for example a file list request. Shown as a red dot.
    /// </summary>
    Failed,
}

/// <summary>
/// Class that holds what every page shows in the sidebar: title, icon, unread counter, status dot and close button.
/// </summary>
public abstract class PageViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that stores the shell, the title and the icon key.
    /// </summary>
    protected PageViewModel(MainWindowViewModel shell, String title, String iconKey, bool canClose)
    {
        this.Shell = shell;
        this._title = title;
        this.IconKey = iconKey;
        this.CanClose = canClose;
        this.OnSelectCommand = new(this.OnSelect);
        this.OnCloseCommand = new(this.OnClose);
    }

    /// <summary>
    /// Method that runs when the page becomes the selected page. It clears the unread counter.
    /// </summary>
    public virtual void OnActivated()
    {
        this.UnreadCount = 0;
        this.HasMention = false;
    }

    /// <summary>
    /// Method that runs after the page was closed.
    /// </summary>
    public virtual void OnClosed()
    {
    }

    /// <summary>
    /// Method that counts a new message while the page is not selected.
    /// </summary>
    protected void MarkUnread(bool isMention)
    {
        if (this.IsSelected)
        {
            return;
        }
        this.UnreadCount++;
        if (isMention)
        {
            this.HasMention = true;
        }
    }

    /// <summary>
    /// Method that selects this page.
    /// </summary>
    private void OnSelect()
    {
        this.Shell.Select(this);
    }

    /// <summary>
    /// Method that closes this page.
    /// </summary>
    private void OnClose()
    {
        this.Shell.ClosePage(this);
    }

    /// <summary>
    /// Command to select the page.
    /// </summary>
    public RelayCommand OnSelectCommand { get; }

    /// <summary>
    /// Command to close the page.
    /// </summary>
    public RelayCommand OnCloseCommand { get; }

    /// <summary>
    /// Title in the sidebar and the page header.
    /// </summary>
    public String Title
    {
        get => this._title;
        set => this.SetProperty(ref this._title, value);
    }

    /// <summary>
    /// Second line of the page, shown under its title on some pages.
    /// </summary>
    public String Subtitle
    {
        get => this._subtitle;
        set
        {
            if (this.SetProperty(ref this._subtitle, value))
            {
                this.OnPropertyChanged(nameof(this.NavToolTip));
            }
        }
    }

    /// <summary>
    /// Text that replaces the subtitle as tooltip of the sidebar entry, for example the state of a running request. Empty means
    /// the subtitle is the tooltip.
    /// </summary>
    public String StatusToolTip
    {
        get => this._statusToolTip;
        set
        {
            if (this.SetProperty(ref this._statusToolTip, value))
            {
                this.OnPropertyChanged(nameof(this.NavToolTip));
            }
        }
    }

    /// <summary>
    /// Tooltip of the sidebar entry: StatusToolTip when it is set, otherwise the subtitle.
    /// </summary>
    public String NavToolTip => this._statusToolTip.Length > 0 ? this._statusToolTip : this._subtitle;

    /// <summary>
    /// Resource key of the sidebar icon.
    /// </summary>
    public String IconKey { get; }

    /// <summary>
    /// Whether the page has a close button.
    /// </summary>
    public bool CanClose { get; }

    /// <summary>
    /// Number of messages that arrived while the page was not selected.
    /// </summary>
    public Int32 UnreadCount
    {
        get => this._unreadCount;
        set
        {
            bool changed = this.SetProperty(ref this._unreadCount, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.HasUnread));
            }
        }
    }

    /// <summary>
    /// Whether the unread counter is shown.
    /// </summary>
    public bool HasUnread => this._unreadCount > 0;

    /// <summary>
    /// Whether an unread message mentions the local user.
    /// </summary>
    public bool HasMention
    {
        get => this._hasMention;
        set => this.SetProperty(ref this._hasMention, value);
    }

    /// <summary>
    /// Whether the page is the selected page.
    /// </summary>
    public bool IsSelected
    {
        get => this._isSelected;
        set => this.SetProperty(ref this._isSelected, value);
    }

    /// <summary>
    /// Connection dot of the sidebar entry.
    /// </summary>
    public PageStatus Status
    {
        get => this._status;
        set
        {
            bool changed = this.SetProperty(ref this._status, value);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.HasStatus));
            this.OnPropertyChanged(nameof(this.IsOnline));
            this.OnPropertyChanged(nameof(this.IsConnecting));
            this.OnPropertyChanged(nameof(this.IsFailed));
            this.OnPropertyChanged(nameof(this.HasStatusDot));
        }
    }

    /// <summary>
    /// Whether a connection dot is shown.
    /// </summary>
    public bool HasStatus => this._status != PageStatus.None;

    /// <summary>
    /// Whether the dot is green.
    /// </summary>
    public bool IsOnline => this._status == PageStatus.Online;

    /// <summary>
    /// Whether the dot is amber.
    /// </summary>
    public bool IsConnecting => this._status == PageStatus.Connecting;

    /// <summary>
    /// Main window view model, used for navigation and notices.
    /// </summary>
    /// <summary>
    /// Whether the status is Failed.
    /// </summary>
    public bool IsFailed => this._status == PageStatus.Failed;

    /// <summary>
    /// Whether the sidebar shows the status dot. While the status is Connecting it shows the loading animation in its place.
    /// </summary>
    public bool HasStatusDot => this._status != PageStatus.None && this._status != PageStatus.Connecting;

    protected MainWindowViewModel Shell { get; }

    private String _title;
    private String _subtitle = String.Empty;
    private String _statusToolTip = String.Empty;
    private Int32 _unreadCount;
    private bool _hasMention;
    private bool _isSelected;
    private PageStatus _status;
}
