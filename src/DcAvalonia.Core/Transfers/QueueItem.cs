using System.Text.Json.Serialization;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that holds one file in the download queue.
/// </summary>
public class QueueItem
{
    /// <summary>
    /// Identifier of the item.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// TTH in base32. Empty for file lists.
    /// </summary>
    public String Tth { get; set; } = String.Empty;

    /// <summary>
    /// File name shown in the queue.
    /// </summary>
    public String FileName { get; set; } = String.Empty;

    /// <summary>
    /// Full local path of the finished file.
    /// </summary>
    public String TargetPath { get; set; } = String.Empty;

    /// <summary>
    /// File size in bytes. Zero for file lists, whose size is not known in advance.
    /// </summary>
    public Int64 Size { get; set; }

    /// <summary>
    /// Bytes received so far: the bytes of finished blocks plus the bytes of blocks that are arriving now.
    /// </summary>
    public Int64 Downloaded { get; set; }

    /// <summary>
    /// Size in bytes of one block of the partial file, as used by DoneBlocks. Zero when no block was stored yet.
    /// </summary>
    public Int64 BlockSize { get; set; }

    /// <summary>
    /// Blocks of the partial file that are downloaded, as ranges of block numbers such as "0-11,14". Empty when there are none.
    /// Blocks can arrive in any order and from several users, so the partial file can have gaps.
    /// </summary>
    public String DoneBlocks { get; set; } = String.Empty;

    /// <summary>
    /// Whether every block in DoneBlocks was checked against its Tiger tree leaf. Only then are the blocks offered to other users
    /// (partial file sharing), and only then is DoneBlocks used without hashing the blocks again when the leaves are known.
    /// </summary>
    public bool BlocksChecked { get; set; }

    /// <summary>
    /// State of the item.
    /// </summary>
    public QueueItemStatus Status { get; set; } = QueueItemStatus.Waiting;

    /// <summary>
    /// Whether the item is a file list.
    /// </summary>
    public bool IsFileList { get; set; }

    /// <summary>
    /// Users who have the file.
    /// </summary>
    public List<QueueSource> Sources { get; set; } = [];

    /// <summary>
    /// Error text of the last failure.
    /// </summary>
    public String ErrorMessage { get; set; } = String.Empty;

    /// <summary>
    /// Local time the item was added.
    /// </summary>
    public DateTime AddedAt { get; set; } = DateTime.Now;

    /// <summary>
    /// Whether the item was removed from the queue. A running transfer stops when it sees this.
    /// </summary>
    [JsonIgnore]
    public bool IsRemoved { get; set; }

    /// <summary>
    /// Path of the temporary file that receives the data.
    /// </summary>
    [JsonIgnore]
    public String TempPath => $"{this.TargetPath}.dctmp";
}
