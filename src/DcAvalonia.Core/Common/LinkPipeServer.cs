using System.IO.Pipes;
using System.Text;

namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that receives the lines a second start of the client hands over through the pipe of LinkPipe, one connection at a time.
/// </summary>
public sealed class LinkPipeServer : IDisposable
{
    /// <summary>
    /// Constructor that stores the data folder. Start opens the pipe.
    /// </summary>
    public LinkPipeServer(String dataDirectory)
    {
        this._dataDirectory = dataDirectory;
    }

    /// <summary>
    /// Method that opens the pipe and waits for lines in the background. It returns false when the pipe cannot be opened, for example
    /// because the path of the socket file is too long; the client then works without the hand-over.
    /// </summary>
    public bool Start()
    {
        String? name = LinkPipe.GetPipeName(this._dataDirectory);
        if (name == null)
        {
            AppLog.Info("Links from a second start cannot be handed over: the path of the data folder is too long for the socket file");
            return false;
        }

        // A socket file left by a client that ended without closing it would block the new pipe. When nobody answers on it, it is removed.
        bool isLeftOver = !OperatingSystem.IsWindows() && File.Exists(name) && !LinkPipe.TrySend(this._dataDirectory, String.Empty, TimeSpan.FromMilliseconds(300));
        if (isLeftOver)
        {
            try
            {
                File.Delete(name);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn($"The left-over socket file {name} could not be removed: {exception.Message}");
            }
        }
        this._loop = Task.Run(() => this.RunAsync(name));
        return true;
    }

    /// <summary>
    /// Method that stops waiting and closes the pipe.
    /// </summary>
    public void Dispose()
    {
        this._stop.Cancel();
        try
        {
            this._loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // The loop ends with the cancellation.
        }
        this._stop.Dispose();
    }

    /// <summary>
    /// Method that accepts one connection after the other and raises LinkReceived for the line each one sends, at most 4096 bytes.
    /// </summary>
    private async Task RunAsync(String name)
    {
        while (!this._stop.IsCancellationRequested)
        {
            try
            {
                await using NamedPipeServerStream server = new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(this._stop.Token).ConfigureAwait(false);
                Byte[] buffer = new Byte[MaxLineBytes];
                Int32 length = 0;
                while (length < buffer.Length)
                {
                    using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(this._stop.Token);
                    limit.CancelAfter(TimeSpan.FromSeconds(5));
                    Int32 read = await server.ReadAsync(buffer.AsMemory(length), limit.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }
                    length += read;
                    if (Array.IndexOf(buffer, (Byte)'\n', 0, length) >= 0)
                    {
                        break;
                    }
                }
                String line = Encoding.UTF8.GetString(buffer, 0, length).Split('\n')[0].Trim();
                this.LinkReceived?.Invoke(this, line);
            }
            catch (OperationCanceledException) when (this._stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException or UnauthorizedAccessException)
            {
                AppLog.Info($"A hand-over through the link pipe failed: {exception.Message}");
                await Task.Delay(500).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Event raised on a worker thread with the line a second start handed over. An empty line means: bring the window to the front.
    /// </summary>
    public event EventHandler<String>? LinkReceived;

    private const Int32 MaxLineBytes = 4096;
    private readonly String _dataDirectory;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
}
