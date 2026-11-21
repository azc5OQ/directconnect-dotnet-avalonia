using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one allowed or blocked user in Settings, Access.
/// </summary>
public sealed class AccessEntryRowViewModel
{
    /// <summary>
    /// Constructor that stores the entry and the action that removes it.
    /// </summary>
    public AccessEntryRowViewModel(AccessEntry entry, Action<AccessEntry> remove)
    {
        this.Entry = entry;
        this._remove = remove;
        this.OnRemoveCommand = new(this.OnRemove);
    }

    /// <summary>
    /// Method that removes the entry from its list.
    /// </summary>
    private void OnRemove()
    {
        this._remove(this.Entry);
    }

    /// <summary>
    /// The entry.
    /// </summary>
    public AccessEntry Entry { get; }

    /// <summary>
    /// Command to remove the entry.
    /// </summary>
    public RelayCommand OnRemoveCommand { get; }

    /// <summary>
    /// Nick of the user.
    /// </summary>
    public String Nick => this.Entry.Nick;

    /// <summary>
    /// Hub, how the user is recognised and when the entry was added.
    /// </summary>
    public String DetailText
    {
        get
        {
            String match = this.Entry.Cid.Length > 0 ? "by CID on every hub" : "by nick on this hub";
            String address = this.Entry.MatchIp ? $" and by IP address {this.Entry.Ip}" : String.Empty;
            String added = this.Entry.AddedAt.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
            return $"{this.Entry.HubName}, recognised {match}{address}, added {added}";
        }
    }

    private readonly Action<AccessEntry> _remove;
}
