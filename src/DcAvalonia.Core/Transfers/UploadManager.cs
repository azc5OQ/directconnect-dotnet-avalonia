using System.Net;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hashing;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that opens shared files for upload, counts the used upload slots and records each request in the upload history.
/// </summary>
public sealed class UploadManager
{
    private const Int64 SmallFileLimit = 64 * 1024;

    /// <summary>
    /// Constructor that stores the share, the hash store, the upload history, the access list and the settings it reads.
    /// </summary>
    public UploadManager(ShareManager share, HashStore hashStore, UploadHistory history, AccessList access, Func<Int32> slotCount, Func<bool> allowedUsersOnly)
    {
        this._share = share;
        this._hashStore = hashStore;
        this._slotCount = slotCount;
        this._allowedUsersOnly = allowedUsersOnly;
        this.History = history;
        this.Access = access;
    }

    /// <summary>
    /// Method that checks whether a user may get a file. It returns the reason for a refusal, or null when the request may go on.
    /// Blocked users, and users who are not allowed when only allowed users may, get nothing, the file list included.
    /// </summary>
    public UploadResult? CheckAccess(IHub hub, HubUser user, IPAddress? address, String identifier)
    {
        String ip = AccessList.FormatAddress(address);
        UploadResult? refusal = this.FindRefusal(hub, user, ip, identifier);
        if (refusal == null)
        {
            return null;
        }
        String fileName = identifier == "files.xml.bz2" ? "File list" : GetRequestedName(identifier);
        RefusedRequest request = new()
        {
            Nick = user.Nick,
            HubName = hub.Name,
            HubAddress = hub.Address,
            Cid = user.Cid,
            Ip = ip,
            FileName = fileName,
            Reason = refusal.Value,
        };
        this.Access.RecordRefusal(request);
        AppLog.Info($"Refused {fileName} to {user.Nick} on {hub.Name}: {refusal.Value}");
        return refusal;
    }

    /// <summary>
    /// Method that opens a requested resource. Type is "file", "tthl" or "list". For "file" the identifier is "files.xml.bz2",
    /// "TTH/root" or a virtual path, for "tthl" it is "TTH/root", and for "list" it is a shared folder such as "/" or "/Music/",
    /// whose partial file list is sent; recursive asks for the content of all its subfolders too (the flag RE1).
    /// It returns null when the resource is not shared or the range is invalid.
    /// </summary>
    public UploadSource? Open(String type, String identifier, Int64 start, Int64 length, bool recursive = false)
    {
        try
        {
            if (type == "tthl")
            {
                return this.OpenLeaves(identifier, start);
            }
            if (type == "list")
            {
                Byte[]? partialList = this._share.GetPartialFileList(identifier, recursive);
                return partialList == null ? null : CreateMemorySource(partialList, $"Partial file list {identifier}", UploadKind.FileList, start, length);
            }
            if (type != "file")
            {
                return null;
            }
            if (identifier == "files.xml.bz2")
            {
                Byte[] list = this._share.GetFileList();
                return CreateMemorySource(list, "File list", UploadKind.FileList, start, length);
            }
            ShareFile? file = this.FindFile(identifier);
            if (file == null)
            {
                return this.OpenPartialFile(identifier, start, length);
            }
            return OpenFile(file, start, length);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Opening {identifier} for upload failed: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// Method that finds why a request is refused, or returns null when it may go on.
    /// </summary>
    private UploadResult? FindRefusal(IHub hub, HubUser user, String ip, String identifier)
    {
        AccessEntry? blocked = this.Access.FindBlocked(hub.Address, user.Nick, user.Cid, ip);
        if (blocked != null)
        {
            return UploadResult.Blocked;
        }
        bool onlyAllowed = this._allowedUsersOnly();
        AccessEntry? allowed = onlyAllowed ? this.Access.FindAllowed(hub.Address, user.Nick, user.Cid) : null;
        if (onlyAllowed && allowed == null)
        {
            return UploadResult.NotAllowed;
        }
        bool fileBlocked = this.Access.IsFileBlocked(hub.Address, user.Nick, user.Cid, identifier);
        return fileBlocked ? UploadResult.FileBlocked : null;
    }

    /// <summary>
    /// Method that takes an upload slot. It returns false when all slots are in use.
    /// </summary>
    public bool TryAcquireSlot()
    {
        Int32 slots = this._slotCount();
        lock (this._sync)
        {
            if (this._usedSlots >= slots)
            {
                return false;
            }
            this._usedSlots++;
            return true;
        }
    }

    /// <summary>
    /// Method that gives back an upload slot.
    /// </summary>
    public void ReleaseSlot()
    {
        lock (this._sync)
        {
            this._usedSlots = Math.Max(0, this._usedSlots - 1);
        }
    }

    /// <summary>
    /// Method that records a finished, interrupted or stopped upload. Tree leaf requests are not recorded, since every download asks for them.
    /// </summary>
    public void RecordUpload(IHub hub, HubUser user, IPAddress? address, String identifier, UploadSource source, DateTime startedAt, Int64 bytesSent, UploadResult? stopReason)
    {
        if (source.Kind == UploadKind.TreeLeaves)
        {
            return;
        }
        UploadResult result = bytesSent >= source.Length ? UploadResult.Completed : stopReason ?? UploadResult.Interrupted;
        this.History.Add(CreateRecord(hub, user, address, identifier, startedAt, result, source.Kind, source.Name, source.LocalPath, source.TotalSize, source.StartOffset, bytesSent));
    }

    /// <summary>
    /// Method that records a refused request. Type is "file" or "tthl", tree leaf requests are not recorded.
    /// </summary>
    public void RecordRefused(IHub hub, HubUser user, IPAddress? address, String type, String identifier, UploadSource? source, UploadResult result)
    {
        if (type != "file")
        {
            return;
        }
        String name = source?.Name ?? GetRequestedName(identifier);
        UploadKind kind = source?.Kind ?? (identifier == "files.xml.bz2" ? UploadKind.FileList : UploadKind.File);
        this.History.Add(CreateRecord(hub, user, address, identifier, DateTime.Now, result, kind, name, source?.LocalPath ?? String.Empty, source?.TotalSize ?? 0, source?.StartOffset ?? 0, 0));
    }

    /// <summary>
    /// Method that creates a history entry with the user details the hub knows.
    /// </summary>
    private static UploadRecord CreateRecord(IHub hub, HubUser user, IPAddress? address, String identifier, DateTime startedAt, UploadResult result, UploadKind kind, String name, String localPath, Int64 fileSize, Int64 startOffset, Int64 bytesSent)
    {
        IPAddress? plain = address != null && address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return new UploadRecord
        {
            StartedAt = startedAt,
            FinishedAt = DateTime.Now,
            Nick = user.Nick,
            HubName = hub.Name,
            HubAddress = hub.Address,
            Cid = user.Cid,
            Ip = plain?.ToString() ?? user.Ip,
            Client = user.Client,
            Kind = kind,
            FileName = name,
            LocalPath = localPath,
            RequestedPath = identifier,
            FileSize = fileSize,
            StartOffset = startOffset,
            BytesSent = bytesSent,
            Result = result,
        };
    }

    /// <summary>
    /// Method that returns a readable name for a request that matched no shared file.
    /// </summary>
    private static String GetRequestedName(String identifier)
    {
        if (identifier == "files.xml.bz2")
        {
            return "File list";
        }
        Int32 slash = identifier.LastIndexOf('/');
        return slash >= 0 && slash < identifier.Length - 1 ? identifier.Substring(slash + 1) : identifier;
    }

    /// <summary>
    /// Method that finds a shared file by "TTH/root" or by virtual path.
    /// </summary>
    private ShareFile? FindFile(String identifier)
    {
        bool isTth = identifier.StartsWith("TTH/", StringComparison.Ordinal);
        if (isTth)
        {
            return this._share.FindByTth(identifier.Substring(4));
        }
        return this._share.FindByVirtualPath(identifier);
    }

    /// <summary>
    /// Method that opens the stored Tiger tree leaves of a file.
    /// </summary>
    private UploadSource? OpenLeaves(String identifier, Int64 start)
    {
        bool isTth = identifier.StartsWith("TTH/", StringComparison.Ordinal);
        if (!isTth)
        {
            return null;
        }
        String root = identifier.Substring(4);
        Byte[]? leaves = this._hashStore.GetLeaves(root) ?? this.PartialFiles?.GetPartialLeaves(root);
        if (leaves == null)
        {
            return null;
        }
        return CreateMemorySource(leaves, "TTH leaves", UploadKind.TreeLeaves, start, -1);
    }

    /// <summary>
    /// Method that opens a range of a file that is still downloading, when the request names it by TTH and every block in the range
    /// is downloaded and checked. The partial file is opened with delete sharing, so the download can still move it to its place.
    /// </summary>
    private UploadSource? OpenPartialFile(String identifier, Int64 start, Int64 length)
    {
        bool isTth = identifier.StartsWith("TTH/", StringComparison.Ordinal);
        PartialFileRange? range = isTth ? this.PartialFiles?.FindPartialRange(identifier.Substring(4), start, length) : null;
        if (range == null)
        {
            return null;
        }
        FileStream stream = new(range.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.Asynchronous);
        if (stream.Length < range.Start + range.Length)
        {
            stream.Dispose();
            return null;
        }
        stream.Position = range.Start;
        AppLog.Info($"Uploading bytes {range.Start} to {range.Start + range.Length} of the partial file {range.Name}");
        return new UploadSource
        {
            Kind = UploadKind.File,
            LocalPath = range.Path,
            Stream = stream,
            Name = range.Name,
            StartOffset = range.Start,
            Length = range.Length,
            TotalSize = range.FileSize,
            NeedsSlot = true,
        };
    }

    /// <summary>
    /// Method that opens a shared file at an offset.
    /// </summary>
    private static UploadSource? OpenFile(ShareFile file, Int64 start, Int64 length)
    {
        FileStream stream = new(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024, FileOptions.SequentialScan | FileOptions.Asynchronous);
        Int64 size = stream.Length;
        if (start < 0 || start > size)
        {
            stream.Dispose();
            return null;
        }
        Int64 count = length < 0 || start + length > size ? size - start : length;
        stream.Position = start;
        return new UploadSource
        {
            Kind = UploadKind.File,
            LocalPath = file.FullPath,
            Stream = stream,
            Name = file.Name,
            StartOffset = start,
            Length = count,
            TotalSize = size,
            NeedsSlot = size > SmallFileLimit,
        };
    }

    /// <summary>
    /// Method that wraps bytes in memory as an upload that needs no slot.
    /// </summary>
    private static UploadSource? CreateMemorySource(Byte[] data, String name, UploadKind kind, Int64 start, Int64 length)
    {
        if (start < 0 || start > data.Length)
        {
            return null;
        }
        Int64 count = length < 0 || start + length > data.Length ? data.Length - start : length;
        MemoryStream stream = new(data, false)
        {
            Position = start,
        };
        return new UploadSource
        {
            Kind = kind,
            Stream = stream,
            Name = name,
            StartOffset = start,
            Length = count,
            TotalSize = data.Length,
            NeedsSlot = false,
        };
    }

    /// <summary>
    /// Record of past upload requests.
    /// </summary>
    public UploadHistory History { get; }

    /// <summary>
    /// Allowed and blocked users, and files refused until the app closes.
    /// </summary>
    public AccessList Access { get; }

    /// <summary>
    /// Files that are still downloading and whose checked blocks may be uploaded (partial file sharing). Null when none are offered.
    /// </summary>
    internal IPartialFileSource? PartialFiles { get; set; }

    /// <summary>
    /// Number of free upload slots.
    /// </summary>
    public Int32 FreeSlots
    {
        get
        {
            lock (this._sync)
            {
                return Math.Max(0, this._slotCount() - this._usedSlots);
            }
        }
    }

    private readonly ShareManager _share;
    private readonly HashStore _hashStore;
    private readonly Func<Int32> _slotCount;
    private readonly Func<bool> _allowedUsersOnly;
    private readonly Lock _sync = new();
    private Int32 _usedSlots;
}
