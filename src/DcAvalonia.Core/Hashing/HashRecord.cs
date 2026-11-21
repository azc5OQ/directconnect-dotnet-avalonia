namespace DcAvalonia.Core.Hashing;

/// <summary>
/// Class that holds the stored hash of one local file with the size and time it was hashed at.
/// </summary>
public class HashRecord
{
    /// <summary>
    /// Full local path of the file.
    /// </summary>
    public String Path { get; set; } = String.Empty;

    /// <summary>
    /// File size when it was hashed.
    /// </summary>
    public Int64 Size { get; set; }

    /// <summary>
    /// Last write time in UTC ticks when it was hashed.
    /// </summary>
    public Int64 ModifiedTicks { get; set; }

    /// <summary>
    /// TTH root in base32.
    /// </summary>
    public String Root { get; set; } = String.Empty;
}
