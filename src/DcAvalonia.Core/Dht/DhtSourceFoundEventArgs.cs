using DcAvalonia.Core.Hubs;

namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that tells that a DHT search found a user who has a file.
/// </summary>
public sealed class DhtSourceFoundEventArgs : EventArgs
{
    /// <summary>
    /// Constructor that stores the file and the user.
    /// </summary>
    public DhtSourceFoundEventArgs(String tth, HubUser user, Int64 size, bool isPartial)
    {
        this.Tth = tth;
        this.User = user;
        this.Size = size;
        this.IsPartial = isPartial;
    }

    /// <summary>
    /// TTH of the file in base32.
    /// </summary>
    public String Tth { get; }

    /// <summary>
    /// The user who has the file.
    /// </summary>
    public HubUser User { get; }

    /// <summary>
    /// Size of the file as the user published it.
    /// </summary>
    public Int64 Size { get; }

    /// <summary>
    /// Whether the user has only part of the file.
    /// </summary>
    public bool IsPartial { get; }
}
