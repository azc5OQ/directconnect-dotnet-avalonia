using CommunityToolkit.Mvvm.Input;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that asks how a user is recognised before the user is blocked: by nick or CID only, or also by IP address.
/// </summary>
public sealed class BlockDialogViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that creates the commands.
    /// </summary>
    public BlockDialogViewModel(MainWindowViewModel shell)
    {
        this.Shell = shell;
        this.OnConfirmCommand = new(this.OnConfirm);
        this.OnCancelCommand = new(this.OnCancel);
    }

    /// <summary>
    /// Method that shows the dialog for a user.
    /// </summary>
    public void Open(AccessEntry candidate)
    {
        this._candidate = candidate;
        this._matchIp = false;
        this.IsOpen = true;
        this.OnPropertyChanged(String.Empty);
    }

    /// <summary>
    /// Method that blocks the user, stops running uploads to the user and closes the dialog.
    /// </summary>
    private void OnConfirm()
    {
        AccessEntry? candidate = this._candidate;
        if (candidate == null)
        {
            return;
        }
        candidate.MatchIp = this._matchIp && this.CanMatchIp;
        candidate.AddedAt = DateTime.Now;
        Int32 stopped = this.Shell.Client.BlockUser(candidate);
        this.IsOpen = false;
        this._candidate = null;
        String stoppedText = stopped switch
        {
            0 => String.Empty,
            1 => " The running upload to them was stopped.",
            _ => $" {stopped} running uploads to them were stopped.",
        };
        this.Shell.ShowNotice($"{candidate.Nick} is blocked from your files.{stoppedText}", false);
    }

    /// <summary>
    /// Method that closes the dialog without blocking.
    /// </summary>
    private void OnCancel()
    {
        this.IsOpen = false;
        this._candidate = null;
    }

    /// <summary>
    /// Method that stores the choice of the two radio buttons.
    /// </summary>
    private void SetMatchIp(bool matchIp)
    {
        bool changed = this.SetProperty(ref this._matchIp, matchIp, nameof(this.IsIdentityAndIp));
        if (changed)
        {
            this.OnPropertyChanged(nameof(this.IsIdentityOnly));
        }
    }

    /// <summary>
    /// The main view model.
    /// </summary>
    public MainWindowViewModel Shell { get; }

    /// <summary>
    /// Command to block the user.
    /// </summary>
    public RelayCommand OnConfirmCommand { get; }

    /// <summary>
    /// Command to close the dialog.
    /// </summary>
    public RelayCommand OnCancelCommand { get; }

    /// <summary>
    /// Whether the dialog is shown.
    /// </summary>
    public bool IsOpen
    {
        get => this._isOpen;
        private set => this.SetProperty(ref this._isOpen, value);
    }

    /// <summary>
    /// Title of the dialog.
    /// </summary>
    public String Title => $"Block {this.Nick}";

    /// <summary>
    /// What blocking does.
    /// </summary>
    public String Description => $"{this.Nick} can no longer browse your files or download from you. Uploads to {this.Nick} that are running now stop. You can unblock the user in Settings, Access.";

    /// <summary>
    /// How the user is recognised without the IP address.
    /// </summary>
    public String IdentityText
    {
        get
        {
            AccessEntry? candidate = this._candidate;
            if (candidate == null)
            {
                return String.Empty;
            }
            bool hasCid = candidate.Cid.Length > 0;
            return hasCid ? $"By client ID (CID). It recognises {candidate.Nick} on every hub, also under another nick." : $"By the nick {candidate.Nick} on {candidate.HubName}. Another nick gets through.";
        }
    }

    /// <summary>
    /// What blocking the IP address does, or why it is not possible.
    /// </summary>
    public String IpText
    {
        get
        {
            AccessEntry? candidate = this._candidate;
            if (candidate == null)
            {
                return String.Empty;
            }
            return this.CanMatchIp ? $"Also by the IP address {candidate.Ip}. It catches a new nick from the same address, and it also blocks other people who share that address, for example behind the same router." : "Also by IP address. The address of this user is unknown, so only the first choice is possible.";
        }
    }

    /// <summary>
    /// Whether the IP address of the user is known.
    /// </summary>
    public bool CanMatchIp => this._candidate != null && this._candidate.Ip.Length > 0;

    /// <summary>
    /// Whether the user is recognised by nick or CID only.
    /// </summary>
    public bool IsIdentityOnly
    {
        get => !this._matchIp;
        set => this.SetMatchIp(!value);
    }

    /// <summary>
    /// Whether the user is also recognised by IP address.
    /// </summary>
    public bool IsIdentityAndIp
    {
        get => this._matchIp;
        set => this.SetMatchIp(value);
    }

    /// <summary>
    /// Nick of the user.
    /// </summary>
    private String Nick => this._candidate?.Nick ?? String.Empty;

    private AccessEntry? _candidate;
    private bool _isOpen;
    private bool _matchIp;
}
