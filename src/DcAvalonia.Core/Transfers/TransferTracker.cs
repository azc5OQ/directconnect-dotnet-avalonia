using System.Diagnostics;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that keeps the running transfers, computes their speeds once per second, keeps the speeds of the last minutes
/// and counts the bytes moved since the start.
/// </summary>
public sealed class TransferTracker : IDisposable
{
    private const Int32 HistorySeconds = 600;

    /// <summary>
    /// Constructor that starts the one second timer.
    /// </summary>
    public TransferTracker()
    {
        this._stopwatch = Stopwatch.StartNew();
        this._timer = new Timer(this.OnTimer, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// Method that adds a running transfer.
    /// </summary>
    public void Add(Transfer transfer)
    {
        lock (this._transfers)
        {
            this._transfers.Add(transfer);
        }
        this.TransferAdded?.Invoke(this, transfer);
    }

    /// <summary>
    /// Method that removes a finished transfer.
    /// </summary>
    public void Remove(Transfer transfer)
    {
        lock (this._transfers)
        {
            bool removed = this._transfers.Remove(transfer);
            if (!removed)
            {
                return;
            }
        }
        this.CountBytes(transfer);
        this.TransferRemoved?.Invoke(this, transfer);
    }

    /// <summary>
    /// Method that returns the speeds of the last minutes, oldest first.
    /// </summary>
    public IReadOnlyList<SpeedSample> GetSpeedHistory()
    {
        lock (this._samples)
        {
            return [.. this._samples];
        }
    }

    /// <summary>
    /// Method that returns a snapshot of the running transfers.
    /// </summary>
    public IReadOnlyList<Transfer> GetAll()
    {
        lock (this._transfers)
        {
            return [.. this._transfers];
        }
    }

    /// <summary>
    /// Method that stops the timer.
    /// </summary>
    public void Dispose()
    {
        this._timer.Dispose();
    }

    /// <summary>
    /// Method that updates the speeds and totals and raises Tick.
    /// </summary>
    private void OnTimer(Object? state)
    {
        Double seconds = this._stopwatch.Elapsed.TotalSeconds;
        this._stopwatch.Restart();
        Double download = 0;
        Double upload = 0;
        foreach (Transfer transfer in this.GetAll())
        {
            transfer.UpdateSpeed(seconds);
            this.CountBytes(transfer);
            if (transfer.Direction == TransferDirection.Download)
            {
                download += transfer.Speed;
                continue;
            }
            upload += transfer.Speed;
        }
        this.DownloadSpeed = download;
        this.UploadSpeed = upload;
        SpeedSample sample = new()
        {
            Time = DateTime.Now,
            Download = download,
            Upload = upload,
        };
        lock (this._samples)
        {
            this._samples.Enqueue(sample);
            while (this._samples.Count > HistorySeconds)
            {
                this._samples.Dequeue();
            }
        }
        this.Tick?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that adds the bytes a transfer moved since the last count to the session totals.
    /// </summary>
    private void CountBytes(Transfer transfer)
    {
        Int64 delta = transfer.TakeUncountedBytes();
        if (transfer.Direction == TransferDirection.Download)
        {
            Interlocked.Add(ref this._sessionDownloaded, delta);
            return;
        }
        Interlocked.Add(ref this._sessionUploaded, delta);
    }

    /// <summary>
    /// Event raised when a transfer starts.
    /// </summary>
    public event EventHandler<Transfer>? TransferAdded;

    /// <summary>
    /// Event raised when a transfer ends.
    /// </summary>
    public event EventHandler<Transfer>? TransferRemoved;

    /// <summary>
    /// Event raised once per second after the speeds were updated.
    /// </summary>
    public event EventHandler? Tick;

    /// <summary>
    /// Total download speed in bytes per second.
    /// </summary>
    public Double DownloadSpeed { get; private set; }

    /// <summary>
    /// Total upload speed in bytes per second.
    /// </summary>
    public Double UploadSpeed { get; private set; }

    /// <summary>
    /// Bytes downloaded since the start.
    /// </summary>
    public Int64 SessionDownloaded => Interlocked.Read(ref this._sessionDownloaded);

    /// <summary>
    /// Bytes uploaded since the start.
    /// </summary>
    public Int64 SessionUploaded => Interlocked.Read(ref this._sessionUploaded);

    private readonly List<Transfer> _transfers = [];
    private readonly Queue<SpeedSample> _samples = new();
    private readonly Timer _timer;
    private readonly Stopwatch _stopwatch;
    private Int64 _sessionDownloaded;
    private Int64 _sessionUploaded;
}
