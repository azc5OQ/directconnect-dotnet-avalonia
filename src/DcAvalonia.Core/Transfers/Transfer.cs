namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Enum that says in which direction a transfer runs.
/// </summary>
public enum TransferDirection
{
    /// <summary>
    /// Data comes from another user.
    /// </summary>
    Download,

    /// <summary>
    /// Data goes to another user.
    /// </summary>
    Upload,
}

/// <summary>
/// Class that holds the progress of one running transfer. The UI reads it on a timer.
/// </summary>
public class Transfer
{
    /// <summary>
    /// Method that adds transferred bytes. It is called from the network task.
    /// </summary>
    public void AddBytes(Int64 count)
    {
        Interlocked.Add(ref this._transferred, count);
    }

    /// <summary>
    /// Method that returns the bytes moved since the last call. The tracker adds them to the session totals.
    /// </summary>
    public Int64 TakeUncountedBytes()
    {
        Int64 now = this.Transferred;
        Int64 delta = now - this._lastCounted;
        this._lastCounted = now;
        return delta;
    }

    /// <summary>
    /// Method that computes the speed from the bytes moved since the last call.
    /// </summary>
    public void UpdateSpeed(Double seconds)
    {
        Int64 now = this.Transferred;
        if (seconds <= 0)
        {
            return;
        }
        Double sample = (now - this._lastSample) / seconds;
        this.Speed = this.Speed == 0 ? sample : (this.Speed * 0.6) + (sample * 0.4);
        this._lastSample = now;
    }

    /// <summary>
    /// Method that asks a running upload to stop. The connection closes at once and the reason goes into the upload history.
    /// </summary>
    public void RequestStop(UploadResult reason)
    {
        // The lock keeps the upload from releasing its stop action while the action runs.
        lock (this._stopSync)
        {
            this.StopReason = reason;
            this._stopAction?.Invoke();
        }
    }

    /// <summary>
    /// Method that sets the action that closes the connection of a running upload, or clears it when the upload ends.
    /// </summary>
    public void SetStopAction(Action? action)
    {
        lock (this._stopSync)
        {
            this._stopAction = action;
        }
    }

    /// <summary>
    /// Identifier of the transfer.
    /// </summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>
    /// Direction of the transfer.
    /// </summary>
    public required TransferDirection Direction { get; init; }

    /// <summary>
    /// Nick of the other user.
    /// </summary>
    public required String Nick { get; init; }

    /// <summary>
    /// Name of the hub the other user is on.
    /// </summary>
    public String HubName { get; init; } = String.Empty;

    /// <summary>
    /// Name of the file.
    /// </summary>
    public required String FileName { get; init; }

    /// <summary>
    /// Number of bytes this transfer moves.
    /// </summary>
    public required Int64 Size { get; init; }

    /// <summary>
    /// Offset in the file where the transfer started.
    /// </summary>
    public Int64 StartOffset { get; init; }

    /// <summary>
    /// Full size of the file.
    /// </summary>
    public Int64 FileSize { get; init; }

    /// <summary>
    /// Bytes moved so far.
    /// </summary>
    public Int64 Transferred => Interlocked.Read(ref this._transferred);

    /// <summary>
    /// Current speed in bytes per second.
    /// </summary>
    public Double Speed { get; private set; }

    /// <summary>
    /// Local time the transfer started.
    /// </summary>
    public DateTime StartedAt { get; } = DateTime.Now;

    /// <summary>
    /// Address of the hub the other user is on.
    /// </summary>
    public String HubAddress { get; init; } = String.Empty;

    /// <summary>
    /// Client ID of the other user on ADC hubs.
    /// </summary>
    public String Cid { get; init; } = String.Empty;

    /// <summary>
    /// IP address of the other side of the connection.
    /// </summary>
    public String Ip { get; init; } = String.Empty;

    /// <summary>
    /// File as the other client requested it, for example "TTH/..." or "files.xml.bz2". Uploads set it.
    /// </summary>
    public String Identifier { get; init; } = String.Empty;

    /// <summary>
    /// Whether the connection with the other client is encrypted with TLS.
    /// </summary>
    public bool IsEncrypted { get; init; }

    /// <summary>
    /// Why the upload was stopped, or null when it was not stopped.
    /// </summary>
    public UploadResult? StopReason { get; private set; }

    /// <summary>
    /// Whether the transfer can be stopped, which holds for uploads while they send.
    /// </summary>
    public bool CanStop
    {
        get
        {
            lock (this._stopSync)
            {
                return this._stopAction != null;
            }
        }
    }

    private readonly Lock _stopSync = new();
    private Int64 _transferred;
    private Int64 _lastSample;
    private Int64 _lastCounted;
    private Action? _stopAction;
}
