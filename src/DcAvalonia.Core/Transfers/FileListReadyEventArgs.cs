namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that carries a downloaded file list.
/// </summary>
public class FileListReadyEventArgs : EventArgs
{
    /// <summary>
    /// Local path of the file list.
    /// </summary>
    public required String Path { get; init; }

    /// <summary>
    /// Nick of the user the list belongs to.
    /// </summary>
    public required String Nick { get; init; }

    /// <summary>
    /// Address of the hub the user is on.
    /// </summary>
    public required String HubAddress { get; init; }

    /// <summary>
    /// CID of the user on ADC hubs.
    /// </summary>
    public String Cid { get; init; } = String.Empty;
}
