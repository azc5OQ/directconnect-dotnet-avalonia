namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that holds an opened upload: the stream positioned at the start offset and the byte count to send.
/// </summary>
public sealed class UploadSource : IDisposable
{
    /// <summary>
    /// Method that closes the stream.
    /// </summary>
    public void Dispose()
    {
        this.Stream.Dispose();
    }

    /// <summary>
    /// What the upload sends.
    /// </summary>
    public UploadKind Kind { get; init; } = UploadKind.File;

    /// <summary>
    /// Full local path of a shared file. Empty for data held in memory.
    /// </summary>
    public String LocalPath { get; init; } = String.Empty;

    /// <summary>
    /// Stream positioned at StartOffset.
    /// </summary>
    public required Stream Stream { get; init; }

    /// <summary>
    /// Name for the transfer list.
    /// </summary>
    public required String Name { get; init; }

    /// <summary>
    /// Offset of the first byte.
    /// </summary>
    public required Int64 StartOffset { get; init; }

    /// <summary>
    /// Number of bytes to send.
    /// </summary>
    public required Int64 Length { get; init; }

    /// <summary>
    /// Full size of the resource.
    /// </summary>
    public required Int64 TotalSize { get; init; }

    /// <summary>
    /// Whether the upload needs a normal slot. File lists, TTH leaves and small files use a free slot.
    /// </summary>
    public required bool NeedsSlot { get; init; }
}
