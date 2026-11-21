namespace DcAvalonia.Core.Hashing;

/// <summary>
/// Class that carries the result of hashing one file.
/// </summary>
public class FileHashedEventArgs : EventArgs
{
    /// <summary>
    /// Full local path of the file.
    /// </summary>
    public String Path { get; init; } = String.Empty;

    /// <summary>
    /// File size that was hashed.
    /// </summary>
    public Int64 Size { get; init; }

    /// <summary>
    /// Last write time in UTC ticks.
    /// </summary>
    public Int64 ModifiedTicks { get; init; }

    /// <summary>
    /// TTH root in base32.
    /// </summary>
    public String Root { get; init; } = String.Empty;
}
