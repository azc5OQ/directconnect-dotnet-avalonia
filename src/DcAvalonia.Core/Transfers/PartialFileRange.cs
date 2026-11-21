namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that names a range of a file that is still downloading and whose blocks in that range are downloaded and checked,
/// so another user can download the range from the partial file.
/// </summary>
internal sealed class PartialFileRange
{
    /// <summary>
    /// Path of the partial file (.dctmp).
    /// </summary>
    public required String Path { get; init; }

    /// <summary>
    /// File name shown in the upload list.
    /// </summary>
    public required String Name { get; init; }

    /// <summary>
    /// Offset of the first byte of the range.
    /// </summary>
    public required Int64 Start { get; init; }

    /// <summary>
    /// Number of bytes in the range.
    /// </summary>
    public required Int64 Length { get; init; }

    /// <summary>
    /// Size of the whole file when it is finished.
    /// </summary>
    public required Int64 FileSize { get; init; }
}
