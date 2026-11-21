using System.Text.Json.Serialization;
using DcAvalonia.Core.Hubs;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that names one user who has a queued file.
/// </summary>
public class QueueSource
{
    /// <summary>
    /// Method that checks whether this source is the given user on the given hub.
    /// </summary>
    public bool Matches(IHub hub, HubUser user)
    {
        bool sameHub = String.Equals(this.HubAddress, hub.Address, StringComparison.OrdinalIgnoreCase);
        if (!sameHub)
        {
            return false;
        }
        if (this.Cid.Length > 0 && user.Cid.Length > 0)
        {
            return this.Cid == user.Cid;
        }
        return this.Nick == user.Nick;
    }

    /// <summary>
    /// Address of the hub the user was found on.
    /// </summary>
    public String HubAddress { get; set; } = String.Empty;

    /// <summary>
    /// Nick of the user.
    /// </summary>
    public String Nick { get; set; } = String.Empty;

    /// <summary>
    /// CID of the user on ADC hubs.
    /// </summary>
    public String Cid { get; set; } = String.Empty;

    /// <summary>
    /// Virtual path of the file at this user, for display.
    /// </summary>
    public String Path { get; set; } = String.Empty;

    /// <summary>
    /// Whether the user downloads the file too and offers only the blocks it has (partial file sharing, the ADC command PSR).
    /// Only blocks in PartialBlocks are requested from such a source.
    /// </summary>
    public bool IsPartial { get; set; }

    /// <summary>
    /// Blocks a partial source has, as ranges with an end that is the first block after the range. Null until the user sent them
    /// in this run of the client.
    /// </summary>
    [JsonIgnore]
    public List<(Int32 Start, Int32 End)>? PartialBlocks { get; set; }

    /// <summary>
    /// Address a partial source sent its blocks from over UDP, empty when they came through the hub.
    /// </summary>
    [JsonIgnore]
    public String PartialHost { get; set; } = String.Empty;

    /// <summary>
    /// UDP port a partial source asked for answers on, or 0.
    /// </summary>
    [JsonIgnore]
    public Int32 PartialUdpPort { get; set; }

    /// <summary>
    /// Local time after which a partial source is asked again which blocks it has.
    /// </summary>
    [JsonIgnore]
    public DateTime NextPartialQuery { get; set; } = DateTime.MinValue;

    /// <summary>
    /// Local time of the last connection request to this source.
    /// </summary>
    [JsonIgnore]
    public DateTime LastAttempt { get; set; } = DateTime.MinValue;

    /// <summary>
    /// Number of connection requests to this source since the last connection that opened. The pause before the next request
    /// grows with it, so a user who never answers is not asked every 30 seconds without end.
    /// </summary>
    [JsonIgnore]
    public Int32 Attempts { get; set; }

    /// <summary>
    /// Local time the last request to this source failed after its connection had opened. Until the pause of GetRetryInterval has passed
    /// since then, the source gets no request, also on a connection the other client opens on its own.
    /// </summary>
    [JsonIgnore]
    public DateTime LastFailure { get; set; } = DateTime.MinValue;

    /// <summary>
    /// What happened at the last attempt to reach this source, as a sentence for the queue, for example that the user was asked
    /// for a connection and has not answered. Empty before the first attempt.
    /// </summary>
    [JsonIgnore]
    public String LastResult { get; set; } = String.Empty;

    /// <summary>
    /// Number of blocks from this source that did not match their leaf hash. The source is dropped after a few of them.
    /// </summary>
    [JsonIgnore]
    public Int32 FailedBlocks { get; set; }
}
