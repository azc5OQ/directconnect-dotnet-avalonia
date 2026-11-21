using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that lets a second start of the client hand its link to the client that already runs on the same data folder, and then exit.
/// Two copies on one data folder would write the same files, so only one runs. The hand-over uses a named pipe that only the same user
/// can open. On Windows its name is made from a hash of the data folder path. On Linux, macOS and Android a named pipe is a socket file,
/// and it is kept inside the data folder as link.socket, so nothing is written outside the folder of the client.
/// </summary>
public static class LinkPipe
{
    /// <summary>
    /// Method that returns the name of the pipe for a data folder, or null when the pipe cannot be used: on Linux, macOS and Android the
    /// path of the socket file may have at most about 100 bytes.
    /// </summary>
    public static String? GetPipeName(String dataDirectory)
    {
        String fullPath = Path.GetFullPath(dataDirectory);
        if (OperatingSystem.IsWindows())
        {
            Byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(fullPath.ToLowerInvariant()));
            return $"DcAvalonia-{Convert.ToHexString(hash, 0, 8)}";
        }
        String socketPath = Path.Combine(fullPath, SocketFileName);
        return Encoding.UTF8.GetByteCount(socketPath) <= MaxSocketPathBytes ? socketPath : null;
    }

    /// <summary>
    /// Method that hands a line to the client that runs on the data folder. It returns false when no client takes it within the time limit.
    /// An empty line asks the running client only to bring its window to the front.
    /// </summary>
    public static bool TrySend(String dataDirectory, String line, TimeSpan timeout)
    {
        String? name = GetPipeName(dataDirectory);
        if (name == null)
        {
            return false;
        }
        bool isMissing = OperatingSystem.IsWindows() ? !IsWindowsPipeOpen(name) : !File.Exists(name);
        if (isMissing)
        {
            return false;
        }
        try
        {
            using NamedPipeClientStream client = new(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect((Int32)timeout.TotalMilliseconds);
            Byte[] bytes = Encoding.UTF8.GetBytes(line.Replace('\n', ' ') + "\n");
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Method that checks in the list of open pipes of Windows whether the pipe exists. Connecting to a pipe that does not exist waits
    /// for the whole time limit, so this check keeps the start of the first copy fast. When the list cannot be read, true is returned
    /// and the connection attempt decides.
    /// </summary>
    private static bool IsWindowsPipeOpen(String name)
    {
        try
        {
            return Directory.EnumerateFiles(@"\\.\pipe\").Any(path => path.EndsWith(name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return true;
        }
    }

    /// <summary>
    /// File name of the socket file on Linux, macOS and Android.
    /// </summary>
    public const String SocketFileName = "link.socket";

    /// <summary>
    /// Longest path of a socket file in bytes. Linux allows 107 and macOS 103, so the smaller limit with some room is used.
    /// </summary>
    public const Int32 MaxSocketPathBytes = 100;
}
