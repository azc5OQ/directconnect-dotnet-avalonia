using System.Net;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that decides who may browse and download the share. It holds the allowed and the blocked users, stored in access.json,
/// the single files refused to a user until the app closes, and the last refused requests since the app started.
/// A user is on one list at most, so allowing a blocked user unblocks them and blocking an allowed user removes the permission.
/// </summary>
public sealed class AccessList
{
    /// <summary>
    /// Number of refused requests kept for display.
    /// </summary>
    private const Int32 MaximumRefusals = 50;

    /// <summary>
    /// Constructor that loads the lists from the data folder.
    /// </summary>
    public AccessList(String dataDirectory)
    {
        this._path = Path.Combine(dataDirectory, "access.json");
        this._data = JsonFile.Load<AccessListData>(this._path);
    }

    /// <summary>
    /// Method that blocks a user. An earlier entry for the same user on either list is replaced.
    /// </summary>
    public void Block(AccessEntry entry)
    {
        lock (this._sync)
        {
            this.RemoveSameUserLocked(entry);
            this._data.Blocked.Add(entry);
            this.SaveLocked();
        }
        String address = entry.MatchIp ? $" and the address {entry.Ip}" : String.Empty;
        AppLog.Info($"Blocked {entry.Nick} on {entry.HubName}{address}");
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that allows a user to browse and download when only allowed users may. An earlier entry for the same user on either list is replaced.
    /// </summary>
    public void Allow(AccessEntry entry)
    {
        entry.MatchIp = false;
        lock (this._sync)
        {
            this.RemoveSameUserLocked(entry);
            this._data.Allowed.Add(entry);
            this.SaveLocked();
        }
        AppLog.Info($"Allowed {entry.Nick} on {entry.HubName}");
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that removes an entry from the list it is on.
    /// </summary>
    public void Remove(AccessEntry entry)
    {
        bool removed = false;
        lock (this._sync)
        {
            removed = this._data.Blocked.Remove(entry) || this._data.Allowed.Remove(entry);
            if (removed)
            {
                this.SaveLocked();
            }
        }
        if (!removed)
        {
            return;
        }
        AppLog.Info($"Removed {entry.Nick} on {entry.HubName} from the access lists");
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that returns a copy of the blocked users.
    /// </summary>
    public IReadOnlyList<AccessEntry> GetBlocked()
    {
        lock (this._sync)
        {
            return this._data.Blocked.ToList();
        }
    }

    /// <summary>
    /// Method that returns a copy of the allowed users.
    /// </summary>
    public IReadOnlyList<AccessEntry> GetAllowed()
    {
        lock (this._sync)
        {
            return this._data.Allowed.ToList();
        }
    }

    /// <summary>
    /// Method that returns the entry that blocks a user, or null when the user is not blocked.
    /// </summary>
    public AccessEntry? FindBlocked(String hubAddress, String nick, String cid, String ip)
    {
        lock (this._sync)
        {
            foreach (AccessEntry entry in this._data.Blocked)
            {
                bool matches = AccessList.Matches(entry, hubAddress, nick, cid, ip);
                if (matches)
                {
                    return entry;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Method that returns the entry that allows a user, or null when the user is not on the allowed list.
    /// </summary>
    public AccessEntry? FindAllowed(String hubAddress, String nick, String cid)
    {
        lock (this._sync)
        {
            foreach (AccessEntry entry in this._data.Allowed)
            {
                bool matches = AccessList.IsSameUser(entry.Cid, entry.HubAddress, entry.Nick, hubAddress, nick, cid);
                if (matches)
                {
                    return entry;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Method that refuses one file to one user until the app closes.
    /// </summary>
    public void BlockFile(BlockedFile file)
    {
        lock (this._sync)
        {
            this._files.RemoveAll(existing => existing.Identifier == file.Identifier && AccessList.IsSameUser(existing.Cid, existing.HubAddress, existing.Nick, file.HubAddress, file.Nick, file.Cid));
            this._files.Add(file);
        }
        AppLog.Info($"Blocked the file {file.FileName} for {file.Nick} until the app closes");
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that allows a refused file again.
    /// </summary>
    public void AllowFile(BlockedFile file)
    {
        bool removed = false;
        lock (this._sync)
        {
            removed = this._files.Remove(file);
        }
        if (!removed)
        {
            return;
        }
        AppLog.Info($"Allowed the file {file.FileName} for {file.Nick} again");
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that returns a copy of the files refused until the app closes.
    /// </summary>
    public IReadOnlyList<BlockedFile> GetBlockedFiles()
    {
        lock (this._sync)
        {
            return this._files.ToList();
        }
    }

    /// <summary>
    /// Method that checks whether a file is refused to a user.
    /// </summary>
    public bool IsFileBlocked(String hubAddress, String nick, String cid, String identifier)
    {
        lock (this._sync)
        {
            return this._files.Any(file => file.Identifier == identifier && AccessList.IsSameUser(file.Cid, file.HubAddress, file.Nick, hubAddress, nick, cid));
        }
    }

    /// <summary>
    /// Method that remembers a refused request. Only the last request of each user is kept.
    /// </summary>
    public void RecordRefusal(RefusedRequest request)
    {
        lock (this._sync)
        {
            this._refusals.RemoveAll(existing => AccessList.IsSameUser(existing.Cid, existing.HubAddress, existing.Nick, request.HubAddress, request.Nick, request.Cid));
            this._refusals.Insert(0, request);
            bool tooMany = this._refusals.Count > AccessList.MaximumRefusals;
            if (tooMany)
            {
                this._refusals.RemoveAt(this._refusals.Count - 1);
            }
        }
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that returns a copy of the refused requests, the newest first.
    /// </summary>
    public IReadOnlyList<RefusedRequest> GetRefusals()
    {
        lock (this._sync)
        {
            return this._refusals.ToList();
        }
    }

    /// <summary>
    /// Method that forgets the refused requests.
    /// </summary>
    public void ClearRefusals()
    {
        lock (this._sync)
        {
            this._refusals.Clear();
        }
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that checks whether an entry recognises a user. ADC users match by CID, NMDC users by nick on the same hub,
    /// and any user by IP address when the entry asks for it.
    /// </summary>
    public static bool Matches(AccessEntry entry, String hubAddress, String nick, String cid, String ip)
    {
        bool sameUser = AccessList.IsSameUser(entry.Cid, entry.HubAddress, entry.Nick, hubAddress, nick, cid);
        if (sameUser)
        {
            return true;
        }
        return entry.MatchIp && entry.Ip.Length > 0 && ip.Length > 0 && entry.Ip == ip;
    }

    /// <summary>
    /// Method that returns an IP address as text, with IPv4 addresses in their usual form.
    /// </summary>
    public static String FormatAddress(IPAddress? address)
    {
        if (address == null)
        {
            return String.Empty;
        }
        IPAddress plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return plain.ToString();
    }

    /// <summary>
    /// Method that compares two users by CID when the listed one has one, otherwise by nick on the same hub.
    /// </summary>
    private static bool IsSameUser(String listedCid, String listedHubAddress, String listedNick, String hubAddress, String nick, String cid)
    {
        if (listedCid.Length > 0)
        {
            return String.Equals(listedCid, cid, StringComparison.Ordinal);
        }
        return listedNick.Length > 0
            && String.Equals(listedNick, nick, StringComparison.OrdinalIgnoreCase)
            && String.Equals(listedHubAddress, hubAddress, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Method that removes the entries for the same user from both lists. The caller holds the lock.
    /// </summary>
    private void RemoveSameUserLocked(AccessEntry entry)
    {
        this._data.Blocked.RemoveAll(existing => AccessList.IsSameUser(existing.Cid, existing.HubAddress, existing.Nick, entry.HubAddress, entry.Nick, entry.Cid));
        this._data.Allowed.RemoveAll(existing => AccessList.IsSameUser(existing.Cid, existing.HubAddress, existing.Nick, entry.HubAddress, entry.Nick, entry.Cid));
    }

    /// <summary>
    /// Method that writes both lists to disk. The caller holds the lock.
    /// </summary>
    private void SaveLocked()
    {
        JsonFile.Save(this._path, this._data);
    }

    /// <summary>
    /// Event raised when a list changed or a request was refused.
    /// </summary>
    public event EventHandler? Changed;

    private readonly Lock _sync = new();
    private readonly String _path;
    private readonly AccessListData _data;
    private readonly List<BlockedFile> _files = [];
    private readonly List<RefusedRequest> _refusals = [];
}
