namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that describes the last refused request of one user since the app started.
/// </summary>
public sealed class RefusedRequest
{
    /// <summary>
    /// Nick of the user.
    /// </summary>
    public required String Nick { get; init; }

    /// <summary>
    /// Name of the hub.
    /// </summary>
    public required String HubName { get; init; }

    /// <summary>
    /// Address of the hub.
    /// </summary>
    public required String HubAddress { get; init; }

    /// <summary>
    /// Client ID of an ADC user.
    /// </summary>
    public required String Cid { get; init; }

    /// <summary>
    /// IP address of the other side of the connection.
    /// </summary>
    public required String Ip { get; init; }

    /// <summary>
    /// File name or "File list".
    /// </summary>
    public required String FileName { get; init; }

    /// <summary>
    /// Why the request was refused.
    /// </summary>
    public required UploadResult Reason { get; init; }

    /// <summary>
    /// Time of the request.
    /// </summary>
    public DateTime RefusedAt { get; } = DateTime.Now;
}
