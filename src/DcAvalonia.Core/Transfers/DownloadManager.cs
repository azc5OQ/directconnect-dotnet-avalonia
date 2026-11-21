using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hashing;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that starts downloads for queued files, hands requests to peer connections and checks the received data.
/// A file is downloaded in blocks. Each block is checked against its Tiger tree leaf when the leaves are known,
/// and several users can send different blocks of the same file at the same time. Checked blocks of large files are offered
/// to other users while the file is downloading (partial file sharing), and other users who offer blocks become partial sources.
/// </summary>
public sealed class DownloadManager : IDisposable, IPartialFileSource
{
    /// <summary>
    /// Smallest file whose blocks are offered to other users while it downloads, 20 MiB as in other clients with partial file sharing.
    /// </summary>
    public const Int64 MinimumPartialFileSize = 20 * 1024 * 1024;

    /// <summary>
    /// Number of bytes one request asks for when a file may come from several users. Smaller requests let a second user join sooner.
    /// </summary>
    private const Int64 RequestSize = 16 * 1024 * 1024;

    /// <summary>
    /// Number of blocks with a wrong hash after which a source is dropped.
    /// </summary>
    private const Int32 MaxFailedBlocks = 3;

    /// <summary>
    /// Largest leaf list that is accepted, in bytes.
    /// </summary>
    internal const Int64 MaxLeafBytes = 16 * 1024 * 1024;

    /// <summary>
    /// Constructor that stores the queue, the hubs, the folder for file lists and the settings the manager reads.
    /// </summary>
    public DownloadManager(DownloadQueue queue, HubManager hubs, String fileListDirectory, Func<String> downloadDirectory, Func<Int32> maxDownloads, Func<Int32> wipePasses, Func<Int32> sourcesPerFile, Func<bool> compressTransfers, HashStore? leafStore = null, Func<bool>? sharePartialFiles = null)
    {
        this._leafStore = leafStore;
        this._sharePartialFiles = sharePartialFiles ?? (() => false);
        this._wipePasses = wipePasses;
        this._queue = queue;
        this._hubs = hubs;
        this._fileListDirectory = fileListDirectory;
        this._downloadDirectory = downloadDirectory;
        this._maxDownloads = maxDownloads;
        this._sourcesPerFile = sourcesPerFile;
        this._compressTransfers = compressTransfers;
        this._timer = new Timer(this.OnTimer);
        this._queue.ItemRemoved += this.OnItemRemoved;
    }

    /// <summary>
    /// Method that connects the manager to the connection manager and starts the five second check.
    /// </summary>
    public void Start(ConnectionManager connections)
    {
        this._connections = connections;
        this._timer.Change(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Method that queues a file from a search result.
    /// </summary>
    public QueueItem QueueSearchResult(SearchResult result)
    {
        String hubAddress = result.Hub?.Address ?? String.Empty;
        QueueItem item = new()
        {
            Tth = result.Tth,
            FileName = result.FileName,
            Size = result.Size,
            TargetPath = Path.Combine(this._downloadDirectory(), SanitizeFileName(result.FileName)),
            Sources = [new QueueSource { HubAddress = hubAddress, Nick = result.Nick, Cid = result.Cid, Path = result.Path, }],
        };
        QueueItem queued = this._queue.Add(item);
        this.TryStartDownloads();
        return queued;
    }

    /// <summary>
    /// Method that queues a file from a file list. The relative folder keeps the folder structure of the list.
    /// </summary>
    public QueueItem QueueFile(String hubAddress, String nick, String cid, FileListFile file, String relativeFolder)
    {
        String folder = Path.Combine(this._downloadDirectory(), relativeFolder);
        QueueItem item = new()
        {
            Tth = file.Tth,
            FileName = file.Name,
            Size = file.Size,
            TargetPath = Path.Combine(folder, SanitizeFileName(file.Name)),
            Sources = [new QueueSource { HubAddress = hubAddress, Nick = nick, Cid = cid, Path = file.VirtualPath, }],
        };
        QueueItem queued = this._queue.Add(item);
        this.TryStartDownloads();
        return queued;
    }

    /// <summary>
    /// Method that queues the file list of a user.
    /// </summary>
    public QueueItem QueueFileList(IHub hub, HubUser user)
    {
        String safeNick = SanitizeFileName(user.Nick);
        String suffix = user.Cid.Length > 0 ? user.Cid.Substring(0, Math.Min(8, user.Cid.Length)) : DateTime.Now.ToString("yyyyMMddHHmmss");
        QueueItem item = new()
        {
            FileName = $"File list of {user.Nick}",
            IsFileList = true,
            TargetPath = Path.Combine(this._fileListDirectory, $"{safeNick}.{suffix}.xml.bz2"),
            Sources = [new QueueSource { HubAddress = hub.Address, Nick = user.Nick, Cid = user.Cid, }],
        };
        QueueItem queued = this._queue.Add(item);
        this.TryStartDownloads();
        return queued;
    }

    /// <summary>
    /// Method that checks whether the queue has something to request from the user.
    /// </summary>
    public bool HasPendingFor(IHub hub, HubUser user)
    {
        lock (this._sync)
        {
            return this.FindCandidates(hub, user).Count > 0 || this.IsWaitingForLeaves(hub, user);
        }
    }

    /// <summary>
    /// Method that returns the next request for a peer connection to the user, like GetNextRequest. When there is none only because
    /// another connection is fetching the leaf hashes of a file this user has, it waits until they arrived, for at most 15 seconds.
    /// </summary>
    public async Task<DownloadRequest?> GetNextRequestAsync(IHub hub, HubUser user, PeerFeatures features, CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.Now.AddSeconds(15);
        while (true)
        {
            DownloadRequest? request = this.GetNextRequest(hub, user, features);
            if (request != null)
            {
                return request;
            }
            bool isWaiting = false;
            lock (this._sync)
            {
                isWaiting = this.IsWaitingForLeaves(hub, user);
            }
            if (!isWaiting || DateTime.Now > deadline)
            {
                return null;
            }
            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that returns the next request a peer connection to the user sends, or null when there is nothing to request.
    /// For a file this is first the leaf hashes, when the other client can send them, and then runs of blocks.
    /// </summary>
    public DownloadRequest? GetNextRequest(IHub hub, HubUser user, PeerFeatures features)
    {
        lock (this._sync)
        {
            foreach (QueueItem item in this.FindCandidates(hub, user))
            {
                QueueSource source = item.Sources.First(candidate => candidate.Matches(hub, user));
                DownloadRequest? request = item.IsFileList ? CreateFileListRequest(item, source) : this.CreateFileRequest(item, source, features);
                if (request == null)
                {
                    continue;
                }
                if (item.Status != QueueItemStatus.Running)
                {
                    this._queue.SetStatus(item, QueueItemStatus.Running, String.Empty);
                }
                return request;
            }
            return null;
        }
    }

    /// <summary>
    /// Method that takes the result of a request. A failed request frees its blocks for another connection, or drops the source
    /// when it does not have the file. The last finished block starts the check of the whole file.
    /// A second result for the same request is ignored, so a connection can report a failure for a request it may have finished.
    /// </summary>
    public async Task CompleteAsync(DownloadRequest request, bool success, String errorMessage, bool sourceLacksFile)
    {
        QueueItem item = request.Item;
        lock (this._sync)
        {
            if (request.IsCompleted)
            {
                return;
            }
            request.IsCompleted = true;
            if (item.IsRemoved)
            {
                this._states.Remove(item.Id);
                return;
            }
            // The pause before the next request to this user starts again from zero only after a request delivered its data.
            // A user whose connection opens but whose requests fail keeps the growing pause, so the client does not reconnect in a loop.
            if (success)
            {
                this.ResetAttempts(request.Source);
            }
        }
        if (request.Kind == DownloadRequestKind.FileList)
        {
            if (!success)
            {
                this.HandleFileListFailure(request, errorMessage, sourceLacksFile);
                return;
            }
            this.FinishFileList(request);
            return;
        }
        bool isFinished = false;
        lock (this._sync)
        {
            BlockDownload state = this.GetState(item);
            state.OpenRequests = Math.Max(0, state.OpenRequests - 1);
            state.LastActivity = DateTime.Now;
            if (request.Kind == DownloadRequestKind.TreeLeaves)
            {
                this.CompleteLeaves(request, state, success, sourceLacksFile);
            }
            else
            {
                this.CompleteBlocks(request, state, success, errorMessage, sourceLacksFile);
            }
            BlockMap? map = state.Map;
            isFinished = success && request.Kind == DownloadRequestKind.FileBlocks && map != null && map.IsComplete && state.OpenRequests == 0 && !state.IsFinishing;
            if (isFinished)
            {
                state.IsFinishing = true;
            }
            // A source without leaf hashes is not an error of the download: the connection goes on and asks for blocks.
            bool isSilent = request.Kind == DownloadRequestKind.TreeLeaves && sourceLacksFile;
            if (!success && !isSilent)
            {
                // The next request to this source waits for the retry pause, also on a connection the other client opens on its own.
                request.Source.LastFailure = DateTime.Now;
                request.Source.LastAttempt = DateTime.Now;
                this.SetLastResult(item, request.Source, errorMessage);
                this.SettleAfterFailure(item, state, errorMessage);
            }
        }
        if (isFinished)
        {
            await this.VerifyAndMoveAsync(item).ConfigureAwait(false);
            this.TryStartDownloads();
        }
    }

    /// <summary>
    /// Method that requests connections to online sources: for waiting items up to the download limit,
    /// and for running files that still have blocks nobody downloads, up to the limit of users per file.
    /// </summary>
    public void TryStartDownloads()
    {
        ConnectionManager? connections = this._connections;
        if (connections == null)
        {
            return;
        }
        IReadOnlyList<QueueItem> items = this._queue.GetItems();
        this.ResetIdleItems(items);
        Int32 running = items.Count(item => item.Status == QueueItemStatus.Running);
        Int32 limit = this._maxDownloads();
        IEnumerable<QueueItem> waiting = items
            .Where(item => item.Status == QueueItemStatus.Waiting)
            .OrderByDescending(item => item.IsFileList)
            .ThenBy(item => item.AddedAt);
        Int32 sourceLimit = Math.Max(1, this._sourcesPerFile());
        foreach (QueueItem item in waiting)
        {
            if (running >= limit && !item.IsFileList)
            {
                break;
            }
            bool requested = this.RequestSource(connections, item);
            if (requested)
            {
                running++;
            }

            // A file larger than one request starts with several users at once, when it has that many sources.
            bool isLarge = !item.IsFileList && item.Size > RequestSize;
            for (Int32 extra = 1; requested && isLarge && extra < sourceLimit; extra++)
            {
                requested = this.RequestSource(connections, item);
            }
        }
        foreach (QueueItem item in items)
        {
            if (item.Status != QueueItemStatus.Running || item.IsFileList)
            {
                continue;
            }
            bool wantsSource = false;
            lock (this._sync)
            {
                wantsSource = this.CanTakeRequest(item, sourceLimit);
            }
            if (wantsSource)
            {
                this.RequestSource(connections, item);
            }
        }
    }

    /// <summary>
    /// Method that stops the timer.
    /// </summary>
    public void Dispose()
    {
        this._queue.ItemRemoved -= this.OnItemRemoved;
        this._timer.Dispose();
    }

    /// <summary>
    /// Method that opens the stream a peer connection writes the received bytes of a request to:
    /// memory for leaf hashes, the partial file for a file list, and a stream that checks each block for a run of blocks.
    /// </summary>
    internal Stream OpenDestination(DownloadRequest request)
    {
        QueueItem item = request.Item;
        if (request.Kind == DownloadRequestKind.TreeLeaves)
        {
            MemoryStream leafData = new();
            request.LeafData = leafData;
            return leafData;
        }
        String? folder = Path.GetDirectoryName(item.TempPath);
        if (folder != null)
        {
            Directory.CreateDirectory(folder);
        }
        if (request.Kind == DownloadRequestKind.FileList)
        {
            return new FileStream(item.TempPath, FileMode.Create, FileAccess.Write, FileShare.Read, 64 * 1024, true);
        }
        lock (this._sync)
        {
            BlockDownload state = this.GetState(item);
            BlockMap map = state.Map ?? throw new InvalidOperationException("The block map of the file is missing.");

            // Several connections write different blocks of the same partial file, so the file is shared for writing.
            FileStream file = new(item.TempPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite, 64 * 1024, true);
            BlockWriteStream writer = new(file, map, state.Leaves, request.FirstBlock, request.BlockCount);
            state.Writers.Add(writer);
            return writer;
        }
    }

    /// <summary>
    /// Method that ends the progress counting of a stream opened with OpenDestination. The caller disposes the stream.
    /// </summary>
    internal void CloseDestination(DownloadRequest request, Stream destination)
    {
        if (destination is not BlockWriteStream writer)
        {
            return;
        }
        lock (this._sync)
        {
            BlockDownload? state = null;
            bool found = this._states.TryGetValue(request.Item.Id, out state);
            if (found && state != null)
            {
                state.Writers.Remove(writer);
            }
        }
    }

    /// <summary>
    /// Method that updates the received byte count of the item after a peer connection wrote count bytes.
    /// </summary>
    internal void ReportProgress(DownloadRequest request, Int64 count)
    {
        QueueItem item = request.Item;
        if (request.Kind == DownloadRequestKind.TreeLeaves)
        {
            return;
        }
        if (request.Kind == DownloadRequestKind.FileList)
        {
            item.Downloaded += count;
            return;
        }
        lock (this._sync)
        {
            BlockDownload? state = null;
            bool found = this._states.TryGetValue(item.Id, out state);
            if (found && state != null)
            {
                UpdateDownloaded(item, state);
            }
        }
    }

    /// <summary>
    /// Method that lists the items the user can get a request for, file lists first, then the oldest item.
    /// </summary>
    private List<QueueItem> FindCandidates(IHub hub, HubUser user)
    {
        Int32 sourceLimit = Math.Max(1, this._sourcesPerFile());
        DateTime now = DateTime.Now;
        return this._queue.GetItems()
            .Where(item => item.Sources.Any(source => source.Matches(hub, user) && now - source.LastFailure >= GetRetryInterval(source)))
            .Where(item => this.CanTakeRequest(item, sourceLimit))
            .OrderByDescending(item => item.IsFileList)
            .ThenBy(item => item.AddedAt)
            .ToList();
    }

    /// <summary>
    /// Method that tells whether the user has a running file whose leaf hashes another connection is fetching now.
    /// Blocks of that file can be requested from the user as soon as the leaves arrived.
    /// </summary>
    private bool IsWaitingForLeaves(IHub hub, HubUser user)
    {
        foreach (QueueItem item in this._queue.GetItems())
        {
            if (item.IsRemoved || item.IsFileList || item.Status != QueueItemStatus.Running)
            {
                continue;
            }
            bool isSource = item.Sources.Any(source => source.Matches(hub, user));
            if (isSource && this.GetState(item).LeavesRequested)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Method that tells whether one more peer connection can get a request for the item: a waiting item always,
    /// a running file while it has blocks nobody downloads and fewer open requests than the limit of users per file.
    /// </summary>
    private bool CanTakeRequest(QueueItem item, Int32 sourceLimit)
    {
        if (item.IsRemoved)
        {
            return false;
        }
        if (item.Status == QueueItemStatus.Waiting)
        {
            return true;
        }
        if (item.Status != QueueItemStatus.Running || item.IsFileList)
        {
            return false;
        }
        BlockDownload state = this.GetState(item);
        if (state.IsFinishing || state.LeavesRequested || state.OpenRequests >= sourceLimit)
        {
            return false;
        }
        return state.Map == null || state.Map.HasFreeBlocks || (state.Map.IsComplete && state.OpenRequests == 0);
    }

    /// <summary>
    /// Method that creates the request for a file list. The list is always fetched from its start.
    /// </summary>
    private static DownloadRequest CreateFileListRequest(QueueItem item, QueueSource source)
    {
        item.Downloaded = 0;
        return new DownloadRequest
        {
            Item = item,
            Source = source,
            Kind = DownloadRequestKind.FileList,
            Identifier = "files.xml.bz2",
            StartOffset = 0,
            Length = -1,
        };
    }

    /// <summary>
    /// Method that creates the next request for a file: the leaf hashes when they are needed and the other client can send them,
    /// otherwise the first run of blocks nobody downloads. It returns null when this connection has to wait.
    /// </summary>
    private DownloadRequest? CreateFileRequest(QueueItem item, QueueSource source, PeerFeatures features)
    {
        BlockDownload state = this.GetState(item);
        state.LastActivity = DateTime.Now;
        String identifier = $"TTH/{item.Tth}";
        if (state.Map == null)
        {
            this.LoadStoredLeaves(item, state);
        }
        if (state.Map == null)
        {
            bool hasRoot = Base32.IsValid(item.Tth, TigerHash.HashSize);
            if (hasRoot && item.Size <= TigerTree.MinimumBlockSize)
            {
                // A file of one block has a single leaf, and that leaf is the root itself. No request is needed.
                this.CreateMap(item, state, [Base32.Decode(item.Tth)]);
            }
            else if (hasRoot && features.SupportsLeaves && !state.LeavesUnavailable)
            {
                state.LeavesRequested = true;
                state.OpenRequests++;
                return new DownloadRequest
                {
                    Item = item,
                    Source = source,
                    Kind = DownloadRequestKind.TreeLeaves,
                    Identifier = identifier,
                    StartOffset = 0,
                    Length = -1,
                };
            }
            else
            {
                this.CreateMap(item, state, null);
            }
        }
        BlockMap map = state.Map!;
        Int32 firstBlock = 0;
        Int32 blockCount = 0;
        if (source.IsPartial && (map.IsComplete || source.PartialBlocks == null))
        {
            // A partial source sends only blocks it has, and nothing is requested before its blocks are known.
            return null;
        }
        if (!map.IsComplete)
        {
            Func<Int32, bool>? isAvailable = source.IsPartial ? GetAvailability(source) : null;
            bool taken = map.TryTake(this.GetBlocksPerRequest(map), isAvailable, out firstBlock, out blockCount);
            if (!taken)
            {
                return null;
            }
        }

        // A complete map gives a request without bytes: an empty file, or a partial file from an earlier run that already holds every block.
        // The connection reports it as finished at once, which starts the check of the whole file.
        Int64 start = map.IsComplete ? 0 : map.GetBlockStart(firstBlock);
        Int64 length = 0;
        for (Int32 index = firstBlock; index < firstBlock + blockCount; index++)
        {
            length += map.GetBlockLength(index);
        }
        state.OpenRequests++;
        return new DownloadRequest
        {
            Item = item,
            Source = source,
            Kind = DownloadRequestKind.FileBlocks,
            Identifier = identifier,
            StartOffset = start,
            Length = length,
            FirstBlock = firstBlock,
            BlockCount = blockCount,
            Compress = features.SupportsCompression && this._compressTransfers() && !IsCompressedFormat(item.FileName),
        };
    }

    /// <summary>
    /// Method that returns a test for the blocks a partial source has.
    /// </summary>
    private static Func<Int32, bool> GetAvailability(QueueSource source)
    {
        List<(Int32 Start, Int32 End)> blocks = source.PartialBlocks ?? [];
        return index => BlockRanges.Contains(blocks, index);
    }

    /// <summary>
    /// Method that creates the block map of an item from leaves stored in an earlier run, so they need not be requested again.
    /// </summary>
    private void LoadStoredLeaves(QueueItem item, BlockDownload state)
    {
        if (this._leafStore == null || item.Size <= TigerTree.MinimumBlockSize || !Base32.IsValid(item.Tth, TigerHash.HashSize))
        {
            return;
        }
        Byte[]? data = this._leafStore.GetDownloadLeaves(item.Tth);
        Byte[][]? leaves = data == null ? null : ParseLeaves(data, item);
        if (leaves != null)
        {
            this.CreateMap(item, state, leaves);
        }
    }

    /// <summary>
    /// Method that returns how many blocks one request covers. With one user per file a request covers every missing block in a row.
    /// </summary>
    private Int32 GetBlocksPerRequest(BlockMap map)
    {
        if (this._sourcesPerFile() <= 1)
        {
            return Int32.MaxValue;
        }
        return (Int32)Math.Max(1, RequestSize / map.BlockSize);
    }

    /// <summary>
    /// Method that creates the block map of an item for the given leaf hashes, or without leaves, and marks the blocks
    /// that the partial file already holds.
    /// </summary>
    private void CreateMap(QueueItem item, BlockDownload state, Byte[][]? leaves)
    {
        Int64 blockSize = leaves == null ? TigerTree.CalculateBlockSize(item.Size) : TigerTree.GetBlockSizeForLeaves(item.Size, leaves.Length);
        BlockMap map = new(item.Size, blockSize);
        state.Map = map;
        state.Leaves = leaves;
        try
        {
            RestoreBlocks(item, map, leaves);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Reading the partial file of {item.FileName} failed, the download starts again: {exception.Message}");
        }
        item.BlockSize = blockSize;
        item.DoneBlocks = map.FormatDone();
        item.Downloaded = map.DoneBytes;
        item.BlocksChecked = leaves != null;
    }

    /// <summary>
    /// Method that marks the blocks the partial file already holds. The stored block list is used when it was written for the same block size.
    /// Otherwise the blocks are hashed and compared with the leaves, and without leaves only a partial file of an earlier version,
    /// which holds one unbroken run of bytes from its start, is used.
    /// </summary>
    private static void RestoreBlocks(QueueItem item, BlockMap map, Byte[][]? leaves)
    {
        FileInfo temp = new(item.TempPath);
        if (!temp.Exists || temp.Length == 0)
        {
            return;
        }
        // Blocks stored without a check against leaves are hashed once the leaves are known.
        bool hasStoredBlocks = item.BlockSize == map.BlockSize && item.DoneBlocks.Length > 0 && (leaves == null || item.BlocksChecked);
        if (hasStoredBlocks)
        {
            map.ParseDone(item.DoneBlocks);
            return;
        }
        if (leaves != null)
        {
            CheckBlocksOnDisk(item, map, leaves);
            return;
        }
        if (item.BlockSize != 0)
        {
            return;
        }
        for (Int32 index = 0; index < map.BlockCount; index++)
        {
            Int64 end = map.GetBlockStart(index) + map.GetBlockLength(index);
            if (end > temp.Length)
            {
                break;
            }
            map.MarkDone(index);
        }
    }

    /// <summary>
    /// Method that hashes every block of the partial file and compares it with its leaf. A matching block is marked as downloaded,
    /// any other block as missing. It returns the number of blocks that were marked as downloaded before and are missing now.
    /// </summary>
    private static Int32 CheckBlocksOnDisk(QueueItem item, BlockMap map, Byte[][] leaves)
    {
        Int32 lost = 0;
        using FileStream file = new(item.TempPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1024 * 1024, FileOptions.SequentialScan);
        TigerBlockHasher hasher = new();
        Byte[] buffer = new Byte[1024 * 1024];
        for (Int32 index = 0; index < map.BlockCount; index++)
        {
            Int64 start = map.GetBlockStart(index);
            Int64 length = map.GetBlockLength(index);
            bool matches = false;
            if (start + length <= file.Length)
            {
                file.Position = start;
                Int64 remaining = length;
                while (remaining > 0)
                {
                    Int32 read = file.Read(buffer, 0, (Int32)Math.Min(buffer.Length, remaining));
                    if (read == 0)
                    {
                        break;
                    }
                    hasher.Append(buffer.AsSpan(0, read));
                    remaining -= read;
                }
                Byte[] hash = hasher.Finish();
                matches = remaining == 0 && hash.AsSpan().SequenceEqual(leaves[index]);
            }
            if (matches)
            {
                map.MarkDone(index);
                continue;
            }
            if (map.IsDone(index))
            {
                lost++;
            }
            map.ClearDone(index);
        }
        return lost;
    }

    /// <summary>
    /// Method that takes the result of a request for leaf hashes. Valid leaves give the block map. A source without leaves,
    /// or with leaves that do not give the TTH of the file, makes the file download without a check of single blocks.
    /// </summary>
    private void CompleteLeaves(DownloadRequest request, BlockDownload state, bool success, bool sourceLacksLeaves)
    {
        QueueItem item = request.Item;
        state.LeavesRequested = false;
        if (!success)
        {
            // A closed connection says nothing about the leaves, so the next connection asks again.
            state.LeavesUnavailable = sourceLacksLeaves;
            return;
        }
        Byte[] data = request.LeafData?.ToArray() ?? [];
        Byte[][]? leaves = ParseLeaves(data, item);
        if (leaves == null)
        {
            AppLog.Warn($"The TTH leaves of {item.FileName} from {request.Source.Nick} do not match the file, blocks are not checked one by one");
            state.LeavesUnavailable = true;
            return;
        }
        this.CreateMap(item, state, leaves);
        try
        {
            this._leafStore?.SaveDownloadLeaves(item.Tth, item.Size, item.BlockSize, data);
        }
        catch (Exception exception) when (exception is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            AppLog.Warn($"Storing the TTH leaves of {item.FileName} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that splits received leaf bytes into hashes and checks that they give the TTH and the size of the item.
    /// It returns null when they do not.
    /// </summary>
    private static Byte[][]? ParseLeaves(Byte[] data, QueueItem item)
    {
        if (data.Length == 0 || data.Length % TigerHash.HashSize != 0)
        {
            return null;
        }
        Int32 count = data.Length / TigerHash.HashSize;
        Byte[][] leaves = new Byte[count][];
        for (Int32 index = 0; index < count; index++)
        {
            leaves[index] = data.AsSpan(index * TigerHash.HashSize, TigerHash.HashSize).ToArray();
        }
        String root = Base32.Encode(TigerTree.ComputeRoot(leaves));
        if (root != item.Tth)
        {
            return null;
        }
        Int64 blockSize = TigerTree.GetBlockSizeForLeaves(item.Size, count);
        Int64 blockCount = (item.Size + blockSize - 1) / blockSize;
        return blockCount == count ? leaves : null;
    }

    /// <summary>
    /// Method that takes the result of a request for blocks: the reservation of its blocks ends, the finished blocks are stored
    /// in the queue, and a source that lacks the file or sent several wrong blocks is dropped.
    /// </summary>
    private void CompleteBlocks(DownloadRequest request, BlockDownload state, bool success, String errorMessage, bool sourceLacksFile)
    {
        QueueItem item = request.Item;
        BlockMap? map = state.Map;
        if (map != null)
        {
            map.Release(request.FirstBlock, request.BlockCount);
            item.BlockSize = map.BlockSize;
            item.DoneBlocks = map.FormatDone();
        }
        UpdateDownloaded(item, state);
        if (success)
        {
            return;
        }
        AppLog.Info($"Download of {item.FileName} from {request.Source.Nick} failed: {errorMessage}");
        if (request.HasFailedBlock)
        {
            request.Source.FailedBlocks++;
        }
        bool dropSource = sourceLacksFile || request.Source.FailedBlocks >= MaxFailedBlocks;
        if (dropSource)
        {
            item.Sources.Remove(request.Source);
        }
        request.Source.LastAttempt = DateTime.Now;
        request.Source.LastFailure = DateTime.Now;
    }

    /// <summary>
    /// Method that sets the state of a file after a failed request: it stays running while other requests are open,
    /// goes back to waiting when sources are left, and fails when none is left.
    /// </summary>
    private void SettleAfterFailure(QueueItem item, BlockDownload state, String errorMessage)
    {
        if (state.OpenRequests > 0)
        {
            this._queue.Save();
            this._queue.NotifyChanged(item);
            return;
        }
        if (item.Sources.Count == 0)
        {
            this._queue.SetStatus(item, QueueItemStatus.Failed, errorMessage);
            return;
        }
        this._queue.SetStatus(item, QueueItemStatus.Waiting, errorMessage);
    }

    /// <summary>
    /// Method that sets the received byte count of a file: the finished blocks plus the bytes of the blocks that are arriving now.
    /// </summary>
    private static void UpdateDownloaded(QueueItem item, BlockDownload state)
    {
        BlockMap? map = state.Map;
        if (map == null)
        {
            return;
        }
        Int64 pending = 0;
        foreach (BlockWriteStream writer in state.Writers)
        {
            pending += writer.PendingBytes;
        }
        item.Downloaded = Math.Min(item.Size, map.DoneBytes + pending);
    }

    /// <summary>
    /// Method that puts running files without an open request back to waiting, so another source can continue them.
    /// This happens when a connection ends between two requests.
    /// </summary>
    private void ResetIdleItems(IReadOnlyList<QueueItem> items)
    {
        DateTime now = DateTime.Now;
        foreach (QueueItem item in items)
        {
            if (item.Status != QueueItemStatus.Running || item.IsFileList)
            {
                continue;
            }
            lock (this._sync)
            {
                BlockDownload state = this.GetState(item);
                bool isIdle = state.OpenRequests == 0 && !state.IsFinishing && now - state.LastActivity > _idleLimit;
                if (isIdle && item.Status == QueueItemStatus.Running)
                {
                    this._queue.SetStatus(item, QueueItemStatus.Waiting, item.ErrorMessage);
                }
            }
        }
    }

    /// <summary>
    /// Method that returns the download state of an item and creates it when the item has none yet.
    /// </summary>
    private BlockDownload GetState(QueueItem item)
    {
        BlockDownload? state = null;
        bool found = this._states.TryGetValue(item.Id, out state);
        if (found && state != null)
        {
            return state;
        }
        state = new BlockDownload();
        this._states[item.Id] = state;
        return state;
    }

    /// <summary>
    /// Method that forgets the download state of an item that left the queue.
    /// </summary>
    private void OnItemRemoved(Object? sender, QueueItem item)
    {
        List<LineConnection>? receivers = null;
        lock (this._sync)
        {
            this._states.Remove(item.Id);
            this._receivers.Remove(item.Id, out receivers);
        }
        this.RemoveStoredLeaves(item);

        // A removed download stops at once, also when the other client sends nothing, so its partial file is closed and can be wiped.
        foreach (LineConnection connection in receivers ?? [])
        {
            _ = CloseReceiverAsync(connection);
        }
    }

    /// <summary>
    /// Method that stores a connection that receives data for an item, so removing the item can close it.
    /// It returns false when the item was removed already.
    /// </summary>
    internal bool AddReceiver(QueueItem item, LineConnection connection)
    {
        lock (this._sync)
        {
            if (item.IsRemoved)
            {
                return false;
            }
            List<LineConnection>? list = null;
            bool found = this._receivers.TryGetValue(item.Id, out list);
            if (!found || list == null)
            {
                list = [];
                this._receivers[item.Id] = list;
            }
            list.Add(connection);
            return true;
        }
    }

    /// <summary>
    /// Method that forgets a connection stored by AddReceiver after it finished receiving.
    /// </summary>
    internal void RemoveReceiver(QueueItem item, LineConnection connection)
    {
        lock (this._sync)
        {
            List<LineConnection>? list = null;
            bool found = this._receivers.TryGetValue(item.Id, out list);
            if (!found || list == null)
            {
                return;
            }
            list.Remove(connection);
            if (list.Count == 0)
            {
                this._receivers.Remove(item.Id);
            }
        }
    }

    /// <summary>
    /// Method that closes a receiving connection. The read in progress then ends with an error, which ends the peer session.
    /// </summary>
    private static async Task CloseReceiverAsync(LineConnection connection)
    {
        try
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
        {
            AppLog.Info($"Closing the connection of a removed download failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that asks one online source of an item for a connection. It returns true when a request went out.
    /// </summary>
    private bool RequestSource(ConnectionManager connections, QueueItem item)
    {
        DateTime now = DateTime.Now;
        foreach (QueueSource source in item.Sources.ToList())
        {
            if (now - source.LastAttempt < GetRetryInterval(source))
            {
                continue;
            }
            IHub? hub = this._hubs.FindHub(source.HubAddress);
            if (hub == null || hub.State != HubState.Connected)
            {
                this.SetLastResult(item, source, "The hub of this user is not connected.");
                continue;
            }
            HubUser? user = source.Cid.Length > 0 ? hub.FindUserByCid(source.Cid) : hub.FindUserByNick(source.Nick);
            if (user == null)
            {
                this.SetLastResult(item, source, $"{source.Nick} is not online.");
                continue;
            }
            bool busy = connections.HasSession(hub, user);
            if (busy)
            {
                continue;
            }
            if (source.IsPartial && !this.HasUsefulBlocks(item, source))
            {
                // A partial source is asked for a connection only when it has blocks that are still missing.
                continue;
            }

            // Two passive users cannot connect without NAT traversal, so no request is sent. Hubs count such requests too
            // and warn or disconnect clients that send many. A user whose mode the hub did not tell may be active and is asked.
            bool isOwnPassive = connections.Client.Mode != ConnectionMode.Active;
            bool canTraverse = connections.Client.AllowNatTraversal && user.SupportsNatTraversal;
            bool cannotConnect = isOwnPassive && user.IsModeKnown && !user.IsActive && !canTraverse;
            if (cannotConnect)
            {
                source.LastAttempt = now;
                this.SetLastResult(item, source, $"You and {user.Nick} are both in passive mode, so neither side can open the connection. The client sends no request and checks again later. See Help, Active and passive mode.");
                continue;
            }

            // The source stays due and is asked at a later round when the wait line of requests to this hub is full.
            bool hasRoom = connections.HasRequestRoom(hub);
            if (!hasRoom)
            {
                continue;
            }
            source.LastAttempt = now;
            source.Attempts++;
            this.SetLastResult(item, source, DescribeRequest(connections, hub, user));
            _ = connections.RequestConnectionAsync(hub, user);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Method that stores what happened at the last attempt to reach a user in every waiting item that has the user as a source.
    /// The peer connection code calls it when a connection to the user fails.
    /// </summary>
    internal void SetSourceResult(IHub hub, HubUser user, String text)
    {
        foreach (QueueItem item in this._queue.GetItems())
        {
            if (item.Status != QueueItemStatus.Waiting)
            {
                continue;
            }
            QueueSource? source = item.Sources.ToList().FirstOrDefault(candidate => candidate.Matches(hub, user));
            if (source != null)
            {
                this.SetLastResult(item, source, text);
            }
        }
    }

    /// <summary>
    /// Method that stores the result text of a source and lets the queue page show it.
    /// </summary>
    private void SetLastResult(QueueItem item, QueueSource source, String text)
    {
        if (source.LastResult == text)
        {
            return;
        }
        source.LastResult = text;
        this._queue.NotifyChanged(item);
    }

    /// <summary>
    /// Method that returns the pause before the next connection request to a source: none before the first request, 30 seconds
    /// after it, and then twice as long after every request without an answer, up to 5 minutes.
    /// </summary>
    private static TimeSpan GetRetryInterval(QueueSource source)
    {
        if (source.Attempts == 0)
        {
            return TimeSpan.Zero;
        }
        Double seconds = _retryInterval.TotalSeconds * Math.Pow(2, Math.Min(source.Attempts - 1, 10));
        return TimeSpan.FromSeconds(Math.Min(seconds, _longestRetryInterval.TotalSeconds));
    }

    /// <summary>
    /// Method that sets the number of requests back to zero for every source that is the same user as the given source,
    /// after a request to that user delivered its data.
    /// </summary>
    private void ResetAttempts(QueueSource reference)
    {
        foreach (QueueItem item in this._queue.GetItems())
        {
            foreach (QueueSource source in item.Sources.ToList())
            {
                bool sameHub = String.Equals(source.HubAddress, reference.HubAddress, StringComparison.OrdinalIgnoreCase);
                bool sameUser = source.Cid.Length > 0 && reference.Cid.Length > 0 ? source.Cid == reference.Cid : source.Nick == reference.Nick;
                if (sameHub && sameUser)
                {
                    source.Attempts = 0;
                }
            }
        }
    }

    /// <summary>
    /// Method that describes a connection request for the queue: what was asked, and the usual reason why no answer comes.
    /// </summary>
    private static String DescribeRequest(ConnectionManager connections, IHub hub, HubUser user)
    {
        bool isOwnPassive = connections.Client.Mode != ConnectionMode.Active;
        if (isOwnPassive && !user.IsActive)
        {
            bool canTraverse = connections.Client.AllowNatTraversal && user.SupportsNatTraversal;
            return canTraverse
                ? $"You and {user.Nick} are both in passive mode. The client tries a connection through both routers, which only some routers let through."
                : $"You and {user.Nick} are both in passive mode, so neither side can open the connection. See Help, Active and passive mode.";
        }
        DateTime? loggedInAt = hub.LoggedInAt;
        bool isNewOnHub = loggedInAt != null && DateTime.Now - loggedInAt.Value < TimeSpan.FromSeconds(75);
        if (isNewOnHub)
        {
            return $"Asked {user.Nick} for a connection. Many hubs pass on no requests during the first minute after login, the client asks again.";
        }
        return $"Asked {user.Nick} for a connection, no answer yet. The client asks again after 30 seconds, then with longer pauses up to 5 minutes. Some hubs pass such requests on only from registered users or after a waiting time, and say so in the hub chat.";
    }

    /// <summary>
    /// Method that puts a failed file list back to waiting or marks it failed when no source is left.
    /// </summary>
    private void HandleFileListFailure(DownloadRequest request, String errorMessage, bool sourceLacksFile)
    {
        QueueItem item = request.Item;
        AppLog.Info($"Download of {item.FileName} from {request.Source.Nick} failed: {errorMessage}");
        item.Downloaded = 0;
        if (sourceLacksFile)
        {
            item.Sources.Remove(request.Source);
        }
        if (item.Sources.Count == 0)
        {
            this._queue.SetStatus(item, QueueItemStatus.Failed, errorMessage);
            return;
        }
        request.Source.LastAttempt = DateTime.Now;
        request.Source.LastFailure = DateTime.Now;
        this._queue.SetStatus(item, QueueItemStatus.Waiting, errorMessage);
    }

    /// <summary>
    /// Method that moves a downloaded file list to its place and raises FileListReady.
    /// </summary>
    private void FinishFileList(DownloadRequest request)
    {
        QueueItem item = request.Item;
        try
        {
            File.Move(item.TempPath, item.TargetPath, true);
            this._queue.SetStatus(item, QueueItemStatus.Completed, String.Empty);
            this._queue.Remove(item);
            FileListReadyEventArgs args = new()
            {
                Path = item.TargetPath,
                Nick = request.Source.Nick,
                HubAddress = request.Source.HubAddress,
                Cid = request.Source.Cid,
            };
            this.FileListReady?.Invoke(this, args);
        }
        catch (IOException exception)
        {
            AppLog.Error($"Moving file list {item.TempPath} failed", exception);
            this._queue.SetStatus(item, QueueItemStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    /// Method that checks the TTH of a finished file and moves it to the download folder. When the check fails and leaf hashes are known,
    /// every block is checked again and only the wrong blocks are downloaded again. Without leaf hashes the whole file is wiped.
    /// </summary>
    private async Task VerifyAndMoveAsync(QueueItem item)
    {
        try
        {
            this._queue.SetStatus(item, QueueItemStatus.Verifying, String.Empty);
            if (item.Size == 0 && !File.Exists(item.TempPath))
            {
                String? tempFolder = Path.GetDirectoryName(item.TempPath);
                if (tempFolder != null)
                {
                    Directory.CreateDirectory(tempFolder);
                }
                await File.WriteAllBytesAsync(item.TempPath, []).ConfigureAwait(false);
            }
            String root = await Task.Run(() => ComputeTth(item.TempPath)).ConfigureAwait(false);
            if (root != item.Tth)
            {
                AppLog.Warn($"TTH mismatch for {item.FileName}: expected {item.Tth}, got {root}");
                bool keepsBlocks = await Task.Run(() => this.RecheckBlocks(item)).ConfigureAwait(false);
                if (keepsBlocks)
                {
                    return;
                }
                // The broken data came from another user, so it is wiped like any other downloaded file.
                SecureDelete.DeleteFile(item.TempPath, this._wipePasses(), null);
                this.ForgetBlocks(item);
                this._queue.SetStatus(item, QueueItemStatus.Failed, "The downloaded data does not match the TTH.");
                return;
            }
            String target = MakeUniquePath(item.TargetPath);
            String? folder = Path.GetDirectoryName(target);
            if (folder != null)
            {
                Directory.CreateDirectory(folder);
            }
            File.Move(item.TempPath, target);
            item.TargetPath = target;
            this.ForgetBlocks(item);
            item.Downloaded = item.Size;
            this._queue.SetStatus(item, QueueItemStatus.Completed, String.Empty);
            AppLog.Info($"Download finished: {target}");
            this.DownloadCompleted?.Invoke(this, item);
        }
        catch (Exception exception)
        {
            AppLog.Error($"Finishing {item.FileName} failed", exception);
            lock (this._sync)
            {
                this.GetState(item).IsFinishing = false;
            }
            this._queue.SetStatus(item, QueueItemStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    /// Method that checks every block of a file whose TTH check failed against its leaf hash. Wrong blocks become missing again
    /// and the file goes back to waiting. It returns false when no leaf hashes are known or no wrong block was found,
    /// in which case the partial file cannot be repaired.
    /// </summary>
    private bool RecheckBlocks(QueueItem item)
    {
        lock (this._sync)
        {
            BlockDownload state = this.GetState(item);
            BlockMap? map = state.Map;
            Byte[][]? leaves = state.Leaves;
            if (map == null || leaves == null)
            {
                return false;
            }
            Int32 lost = CheckBlocksOnDisk(item, map, leaves);
            if (lost == 0)
            {
                return false;
            }
            item.DoneBlocks = map.FormatDone();
            item.Downloaded = map.DoneBytes;
            state.IsFinishing = false;
            state.LastActivity = DateTime.Now;
            this._queue.SetStatus(item, QueueItemStatus.Waiting, $"{lost} blocks did not match the TTH and are downloaded again.");
            return true;
        }
    }

    /// <summary>
    /// Method that removes the block state of an item whose partial file is gone: moved to its place or wiped.
    /// </summary>
    private void ForgetBlocks(QueueItem item)
    {
        lock (this._sync)
        {
            this._states.Remove(item.Id);
        }
        item.BlockSize = 0;
        item.DoneBlocks = String.Empty;
        item.Downloaded = 0;
        item.BlocksChecked = false;
        this.RemoveStoredLeaves(item);
    }

    /// <summary>
    /// Method that deletes the stored leaves of an item.
    /// </summary>
    private void RemoveStoredLeaves(QueueItem item)
    {
        if (this._leafStore == null || item.Tth.Length == 0)
        {
            return;
        }
        try
        {
            this._leafStore.RemoveDownloadLeaves(item.Tth);
        }
        catch (Exception exception) when (exception is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or ObjectDisposedException)
        {
            AppLog.Warn($"Deleting the stored TTH leaves of {item.FileName} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that returns the blocks of a downloading file that are offered to other users: only for files of at least
    /// MinimumPartialFileSize whose blocks were checked against leaves, and only while partial file sharing is on.
    /// It returns null when nothing is offered.
    /// </summary>
    internal List<(Int32 Start, Int32 End)>? GetSharedParts(String tth)
    {
        lock (this._sync)
        {
            BlockMap? map = this.FindOfferedMap(tth, out QueueItem? item);
            if (map == null || item == null)
            {
                return null;
            }
            List<(Int32 Start, Int32 End)> ranges = BlockRanges.FromMap(map);
            return ranges.Count > 0 ? ranges : null;
        }
    }

    /// <summary>
    /// Method that returns the range of an offered partial file when every block in it is downloaded and checked.
    /// </summary>
    PartialFileRange? IPartialFileSource.FindPartialRange(String tth, Int64 start, Int64 length)
    {
        lock (this._sync)
        {
            BlockMap? map = this.FindOfferedMap(tth, out QueueItem? item);
            if (map == null || item == null || start < 0 || start >= item.Size)
            {
                return null;
            }
            Int64 end = length < 0 || start + length > item.Size ? item.Size : start + length;
            Int32 firstBlock = (Int32)(start / map.BlockSize);
            Int32 lastBlock = (Int32)((end - 1) / map.BlockSize);
            for (Int32 index = firstBlock; index <= lastBlock; index++)
            {
                if (!map.IsDone(index))
                {
                    return null;
                }
            }
            return new PartialFileRange
            {
                Path = item.TempPath,
                Name = item.FileName,
                Start = start,
                Length = end - start,
                FileSize = item.Size,
            };
        }
    }

    /// <summary>
    /// Method that returns the leaves of an offered partial file.
    /// </summary>
    Byte[]? IPartialFileSource.GetPartialLeaves(String tth)
    {
        lock (this._sync)
        {
            BlockMap? map = this.FindOfferedMap(tth, out QueueItem? item);
            Byte[][]? leaves = map == null || item == null ? null : this.GetState(item).Leaves;
            if (leaves == null)
            {
                return null;
            }
            Byte[] data = new Byte[leaves.Length * TigerHash.HashSize];
            for (Int32 index = 0; index < leaves.Length; index++)
            {
                leaves[index].CopyTo(data, index * TigerHash.HashSize);
            }
            return data;
        }
    }

    /// <summary>
    /// Method that finds the waiting or running file with the TTH whose blocks may be offered, and returns its block map.
    /// The map is created from stored leaves when the file was not requested yet in this run. The caller holds the lock.
    /// </summary>
    private BlockMap? FindOfferedMap(String tth, out QueueItem? item)
    {
        item = null;
        if (!this._sharePartialFiles() || tth.Length == 0)
        {
            return null;
        }
        item = this._queue.GetItems().FirstOrDefault(candidate => candidate.Tth == tth && !candidate.IsFileList && !candidate.IsRemoved
            && (candidate.Status == QueueItemStatus.Waiting || candidate.Status == QueueItemStatus.Running || candidate.Status == QueueItemStatus.Paused));
        if (item == null || item.Size < MinimumPartialFileSize)
        {
            return null;
        }
        BlockDownload state = this.GetState(item);
        if (state.Map == null)
        {
            this.LoadStoredLeaves(item, state);
        }
        bool isOffered = state.Map != null && state.Leaves != null && item.BlocksChecked && !state.IsFinishing;
        return isOffered ? state.Map : null;
    }

    /// <summary>
    /// Method that takes the blocks another user offers for a file (the ADC command PSR). When the file is queued, the user becomes
    /// a partial source, or the blocks of an existing partial source are updated. A source that has the whole file stays as it is.
    /// It returns true when the file is queued.
    /// </summary>
    internal bool HandlePartialResult(IHub hub, HubUser user, String tth, List<(Int32 Start, Int32 End)> blocks, String host, Int32 udpPort)
    {
        QueueItem? item;
        bool isAdded = false;
        lock (this._sync)
        {
            item = this._queue.GetItems().FirstOrDefault(candidate => candidate.Tth == tth && !candidate.IsFileList && !candidate.IsRemoved
                && candidate.Status != QueueItemStatus.Completed && candidate.Status != QueueItemStatus.Verifying);
            if (item == null)
            {
                return false;
            }
            QueueSource? source = item.Sources.FirstOrDefault(candidate => candidate.Matches(hub, user));
            if (source != null && !source.IsPartial)
            {
                return true;
            }
            if (source == null)
            {
                source = new QueueSource
                {
                    HubAddress = hub.Address,
                    Nick = user.Nick,
                    Cid = user.Cid,
                    IsPartial = true,
                };
                item.Sources.Add(source);
                isAdded = true;
                AppLog.Info($"{user.Nick} offers {blocks.Count} block ranges of {item.FileName} and became a partial source");
            }
            source.PartialBlocks = blocks;
            source.PartialHost = host;
            source.PartialUdpPort = udpPort;
            source.NextPartialQuery = DateTime.Now + PartialQueryInterval;
        }
        if (item.Status == QueueItemStatus.Failed)
        {
            this._queue.SetStatus(item, QueueItemStatus.Waiting, String.Empty);
        }
        else if (isAdded)
        {
            this._queue.Save();
            this._queue.NotifyChanged(item);
        }
        return true;
    }

    /// <summary>
    /// Method that adds a user who has the whole file as a source of the queued file with the TTH, for example a source the DHT found.
    /// Nothing changes when the user is a source already or the file is not queued. It returns true when the source was added.
    /// </summary>
    public bool AddSource(IHub hub, HubUser user, String tth)
    {
        QueueItem? item;
        lock (this._sync)
        {
            item = this._queue.GetItems().FirstOrDefault(candidate => candidate.Tth == tth && !candidate.IsFileList && !candidate.IsRemoved
                && candidate.Status != QueueItemStatus.Completed && candidate.Status != QueueItemStatus.Verifying);
            if (item == null || item.Sources.Any(candidate => candidate.Matches(hub, user)))
            {
                return false;
            }
            item.Sources.Add(new QueueSource
            {
                HubAddress = hub.Address,
                Nick = user.Nick,
                Cid = user.Cid,
            });
        }
        AppLog.Info($"{user.Nick} on {hub.Name} has {item.FileName} and became a source");
        if (item.Status == QueueItemStatus.Failed)
        {
            this._queue.SetStatus(item, QueueItemStatus.Waiting, String.Empty);
        }
        else
        {
            this._queue.Save();
            this._queue.NotifyChanged(item);
        }
        return true;
    }

    /// <summary>
    /// Method that returns the waiting files with a TTH that have no source online now, oldest first, so other networks can search for them.
    /// </summary>
    public IReadOnlyList<(String Tth, Int64 Size)> GetFilesWithoutOnlineSource()
    {
        List<(String Tth, Int64 Size)> files = [];
        foreach (QueueItem item in this._queue.GetItems().OrderBy(candidate => candidate.AddedAt))
        {
            bool isWanted = !item.IsFileList && !item.IsRemoved && item.Tth.Length > 0
                && (item.Status == QueueItemStatus.Waiting || item.Status == QueueItemStatus.Failed);
            if (!isWanted)
            {
                continue;
            }
            bool hasOnlineSource = item.Sources.Any(source =>
            {
                IHub? hub = this._hubs.FindHub(source.HubAddress);
                HubUser? user = hub == null || hub.State != HubState.Connected ? null : source.Cid.Length > 0 ? hub.FindUserByCid(source.Cid) : hub.FindUserByNick(source.Nick);
                return user != null && !source.IsPartial;
            });
            if (!hasOnlineSource)
            {
                files.Add((item.Tth, item.Size));
            }
        }
        return files;
    }

    /// <summary>
    /// Method that returns the files that are downloading and whose checked blocks are offered (partial file sharing), with TTH and size.
    /// </summary>
    public IReadOnlyList<(String Tth, Int64 Size)> GetOfferedPartialFiles()
    {
        List<(String Tth, Int64 Size)> files = [];
        foreach (QueueItem item in this._queue.GetItems())
        {
            if (item.IsFileList || item.Size < MinimumPartialFileSize)
            {
                continue;
            }
            List<(Int32 Start, Int32 End)>? parts = this.GetSharedParts(item.Tth);
            if (parts != null)
            {
                files.Add((item.Tth, item.Size));
            }
        }
        return files;
    }

    /// <summary>
    /// Method that returns up to maxCount partial sources that are due to be asked again which blocks they have,
    /// and sets their next time five minutes later.
    /// </summary>
    internal List<(QueueItem Item, QueueSource Source)> TakePartialQueries(Int32 maxCount)
    {
        List<(QueueItem Item, QueueSource Source)> due = [];
        DateTime now = DateTime.Now;
        lock (this._sync)
        {
            foreach (QueueItem item in this._queue.GetItems())
            {
                bool isActive = item.Status == QueueItemStatus.Waiting || item.Status == QueueItemStatus.Running;
                if (!isActive || item.IsFileList || item.IsRemoved)
                {
                    continue;
                }
                foreach (QueueSource source in item.Sources)
                {
                    if (due.Count >= maxCount)
                    {
                        return due;
                    }
                    if (source.IsPartial && source.NextPartialQuery <= now)
                    {
                        source.NextPartialQuery = now + PartialQueryInterval;
                        due.Add((item, source));
                    }
                }
            }
        }
        return due;
    }

    /// <summary>
    /// Method that tells whether a partial source has a block of the item that is neither downloaded nor reserved.
    /// Before the block map exists the source is asked, since the leaves come first.
    /// </summary>
    private bool HasUsefulBlocks(QueueItem item, QueueSource source)
    {
        if (source.PartialBlocks == null || source.PartialBlocks.Count == 0)
        {
            return false;
        }
        lock (this._sync)
        {
            BlockMap? map = this.GetState(item).Map;
            return map == null || map.HasFreeBlock(GetAvailability(source));
        }
    }

    /// <summary>
    /// Method that runs the periodic check.
    /// </summary>
    private void OnTimer(Object? state)
    {
        try
        {
            this.TryStartDownloads();
        }
        catch (Exception exception)
        {
            AppLog.Error("Download check failed", exception);
        }
    }

    /// <summary>
    /// Method that computes the TTH of a local file.
    /// </summary>
    private static String ComputeTth(String path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        TigerTreeResult tree = TigerTree.Compute(stream, stream.Length, null, CancellationToken.None);
        return tree.RootBase32;
    }

    /// <summary>
    /// Method that tells from the file name whether the content is already compressed, so compressing the transfer would not make it smaller.
    /// </summary>
    private static bool IsCompressedFormat(String fileName)
    {
        String extension = Path.GetExtension(fileName).ToLowerInvariant();
        return _compressedExtensions.Contains(extension);
    }

    /// <summary>
    /// Method that adds " (n)" to a file name when the target already exists.
    /// </summary>
    private static String MakeUniquePath(String path)
    {
        bool exists = File.Exists(path);
        if (!exists)
        {
            return path;
        }
        String folder = Path.GetDirectoryName(path) ?? String.Empty;
        String name = Path.GetFileNameWithoutExtension(path);
        String extension = Path.GetExtension(path);
        for (Int32 counter = 1; counter < 1000; counter++)
        {
            String candidate = Path.Combine(folder, $"{name} ({counter}){extension}");
            exists = File.Exists(candidate);
            if (!exists)
            {
                return candidate;
            }
        }
        return Path.Combine(folder, $"{name} ({Guid.NewGuid():N}){extension}");
    }

    /// <summary>
    /// Method that replaces characters that are not allowed in file names on any of the three systems.
    /// </summary>
    private static String SanitizeFileName(String name)
    {
        Char[] invalid = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];
        Char[] cleanedChars = name
            .Select(character => invalid.Contains(character) || character < ' ' ? '_' : character)
            .ToArray();
        String cleaned = new(cleanedChars);
        return cleaned.Trim().TrimEnd('.');
    }

    /// <summary>
    /// Event raised after a file list was downloaded.
    /// </summary>
    public event EventHandler<FileListReadyEventArgs>? FileListReady;

    /// <summary>
    /// Event raised after a file was downloaded and checked.
    /// </summary>
    public event EventHandler<QueueItem>? DownloadCompleted;

    /// <summary>
    /// Time after which a partial source is asked again which blocks it has.
    /// </summary>
    internal static readonly TimeSpan PartialQueryInterval = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan _retryInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _longestRetryInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _idleLimit = TimeSpan.FromSeconds(15);
    private static readonly HashSet<String> _compressedExtensions =
    [
        ".zip", ".rar", ".7z", ".gz", ".bz2", ".xz", ".zst", ".cab", ".jar", ".apk",
        ".mp3", ".ogg", ".opus", ".m4a", ".aac", ".flac", ".wma",
        ".mkv", ".mp4", ".m4v", ".avi", ".mov", ".wmv", ".webm", ".mpg", ".mpeg", ".ts",
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".heic",
    ];
    private readonly DownloadQueue _queue;
    private readonly HubManager _hubs;
    private readonly String _fileListDirectory;
    private readonly Func<String> _downloadDirectory;
    private readonly Func<Int32> _maxDownloads;
    private readonly Func<Int32> _wipePasses;
    private readonly Func<Int32> _sourcesPerFile;
    private readonly Func<bool> _compressTransfers;
    private readonly HashStore? _leafStore;
    private readonly Func<bool> _sharePartialFiles;
    private readonly Timer _timer;
    private readonly Lock _sync = new();
    private readonly Dictionary<Guid, BlockDownload> _states = [];
    private readonly Dictionary<Guid, List<LineConnection>> _receivers = [];
    private ConnectionManager? _connections;
}
