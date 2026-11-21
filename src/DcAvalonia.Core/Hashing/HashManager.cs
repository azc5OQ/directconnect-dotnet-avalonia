using System.Diagnostics;
using System.Threading.Channels;
using DcAvalonia.Core.Common;

namespace DcAvalonia.Core.Hashing;

/// <summary>
/// Class that hashes queued files one by one on a background task and stores the results.
/// </summary>
public sealed class HashManager : IDisposable
{
    /// <summary>
    /// Constructor that starts the background hashing task.
    /// </summary>
    public HashManager(HashStore store)
    {
        this._store = store;
        this._worker = Task.Run(this.RunAsync);
    }

    /// <summary>
    /// Method that queues a file for hashing. A file already in the queue is skipped.
    /// </summary>
    public void Enqueue(String path, Int64 size)
    {
        lock (this._queued)
        {
            bool added = this._queued.Add(path);
            if (!added)
            {
                return;
            }
            this.PendingBytes += size;
            this.PendingFiles++;
        }
        this._channel.Writer.TryWrite(path);
        this.ProgressChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that stops the background task.
    /// </summary>
    public void Dispose()
    {
        this._channel.Writer.TryComplete();
        this._cancellation.Cancel();
        try
        {
            this._worker.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // The worker ends with a cancellation exception, which is the expected way to stop it.
        }
        this._cancellation.Dispose();
    }

    /// <summary>
    /// Method that takes files from the queue and hashes them until the manager is disposed.
    /// </summary>
    private async Task RunAsync()
    {
        CancellationToken token = this._cancellation.Token;
        await foreach (String path in this._channel.Reader.ReadAllAsync(token))
        {
            this.HashOne(path, token);
        }
    }

    /// <summary>
    /// Method that hashes one file, stores the tree and raises FileHashed.
    /// </summary>
    private void HashOne(String path, CancellationToken token)
    {
        Int64 size = 0;
        try
        {
            FileInfo info = new(path);
            bool status = info.Exists;
            if (!status)
            {
                return;
            }
            size = info.Length;
            Int64 modifiedTicks = info.LastWriteTimeUtc.Ticks;
            this.CurrentFile = path;
            Stopwatch stopwatch = Stopwatch.StartNew();
            Int64 done = 0;
            FileStreamOptions options = new()
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.ReadWrite,
                Options = FileOptions.SequentialScan,
                BufferSize = 0,
            };
            using FileStream stream = new(path, options);
            TigerTreeResult tree = TigerTree.Compute(stream, size, read =>
            {
                done += read;
                this.CurrentFileProgress = size == 0 ? 1 : (Double)done / size;
                Double seconds = stopwatch.Elapsed.TotalSeconds;
                this.BytesPerSecond = seconds > 0.2 ? done / seconds : this.BytesPerSecond;
                this.ProgressChanged?.Invoke(this, EventArgs.Empty);
            }, token);
            this._store.Save(path, size, modifiedTicks, tree);
            FileHashedEventArgs args = new()
            {
                Path = path,
                Size = size,
                ModifiedTicks = modifiedTicks,
                Root = tree.RootBase32,
            };
            this.FileHashed?.Invoke(this, args);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            AppLog.Error($"Hashing {path} failed", exception);
        }
        finally
        {
            lock (this._queued)
            {
                this._queued.Remove(path);
                this.PendingFiles = Math.Max(0, this.PendingFiles - 1);
                this.PendingBytes = Math.Max(0, this.PendingBytes - size);
                if (this.PendingFiles == 0)
                {
                    this.CurrentFile = null;
                    this.BytesPerSecond = 0;
                }
            }
            this.ProgressChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Event raised after a file was hashed and stored.
    /// </summary>
    public event EventHandler<FileHashedEventArgs>? FileHashed;

    /// <summary>
    /// Event raised when the queue or the progress of the current file changes.
    /// </summary>
    public event EventHandler? ProgressChanged;

    /// <summary>
    /// Number of files waiting or being hashed.
    /// </summary>
    public Int32 PendingFiles { get; private set; }

    /// <summary>
    /// Number of bytes waiting or being hashed.
    /// </summary>
    public Int64 PendingBytes { get; private set; }

    /// <summary>
    /// Path of the file being hashed, or null when the queue is empty.
    /// </summary>
    public String? CurrentFile { get; private set; }

    /// <summary>
    /// Progress of the current file from 0 to 1.
    /// </summary>
    public Double CurrentFileProgress { get; private set; }

    /// <summary>
    /// Hashing speed of the current file.
    /// </summary>
    public Double BytesPerSecond { get; private set; }

    private readonly HashStore _store;
    private readonly Channel<String> _channel = Channel.CreateUnbounded<String>();
    private readonly HashSet<String> _queued = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Task _worker;
}
