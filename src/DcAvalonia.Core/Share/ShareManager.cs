using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hashing;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that scans the shared folders, tracks hashes, answers searches and builds the file list.
/// </summary>
public sealed class ShareManager : IDisposable
{
    /// <summary>
    /// Constructor that subscribes to the hash manager.
    /// </summary>
    public ShareManager(HashStore store, HashManager hasher, String cid, String generator)
    {
        this._store = store;
        this._hasher = hasher;
        this._cid = cid;
        this._generator = generator;
        this._hasher.FileHashed += this.OnFileHashed;
        this._changeTimer = new Timer(this.OnChangeTimer);
    }

    /// <summary>
    /// Method that scans the folders again on a background task and queues new or changed files for hashing.
    /// </summary>
    public async Task RefreshAsync(IReadOnlyList<SharedFolder> folders)
    {
        await this._refreshLock.WaitAsync().ConfigureAwait(false);
        try
        {
            this.IsRefreshing = true;
            this.RaiseChanged();
            AppLog.Info($"Share refresh of {folders.Count} folders started");
            await Task.Run(() => this.Scan(folders)).ConfigureAwait(false);
            AppLog.Info($"Share refresh done, {this.ScannedFiles} files, {this._hasher.PendingFiles} queued for hashing");
        }
        catch (Exception exception)
        {
            AppLog.Error("Share refresh failed", exception);
        }
        finally
        {
            this.IsRefreshing = false;
            this._refreshLock.Release();
            this.RaiseChanged();
        }
    }

    /// <summary>
    /// Method that finds a hashed file by TTH.
    /// </summary>
    public ShareFile? FindByTth(String tth)
    {
        ShareFile? file = null;
        lock (this._sync)
        {
            this._byTth.TryGetValue(tth, out file);
        }
        return file;
    }

    /// <summary>
    /// Method that returns the TTH roots of all hashed files, in base32.
    /// </summary>
    public List<String> GetAllTths()
    {
        lock (this._sync)
        {
            return [.. this._byTth.Keys];
        }
    }

    /// <summary>
    /// Method that finds a hashed file by its virtual path, with or without a leading '/'.
    /// </summary>
    public ShareFile? FindByVirtualPath(String virtualPath)
    {
        String normalized = virtualPath.Replace('\\', '/').Trim('/');
        lock (this._sync)
        {
            return this._allFiles.FirstOrDefault(file => file.Tth != null && String.Equals(file.VirtualPath, normalized, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Method that finds hashed files and folders that match a query, up to maxResults.
    /// </summary>
    public List<ShareMatch> Search(SearchQuery query, Int32 maxResults)
    {
        List<ShareMatch> matches = [];
        if (query.Tth != null)
        {
            ShareFile? file = this.FindByTth(query.Tth);
            if (file != null)
            {
                matches.Add(ToMatch(file));
            }
            return matches;
        }
        if (query.Terms.Count == 0)
        {
            return matches;
        }
        lock (this._sync)
        {
            bool includeFiles = query.FileType != SearchFileType.Directory;
            bool includeDirectories = query.FileType == SearchFileType.Any || query.FileType == SearchFileType.Directory;

            // Files come first, so folders do not use up the result limit before any file is listed.
            if (includeFiles)
            {
                AddFileMatches(this._allFiles, query, matches, maxResults);
            }
            if (includeDirectories)
            {
                AddDirectoryMatches(this._allDirectories, query, matches, maxResults);
            }
        }
        return matches;
    }

    /// <summary>
    /// Method that adds hashed files whose virtual path matches the query.
    /// </summary>
    private static void AddFileMatches(List<ShareFile> files, SearchQuery query, List<ShareMatch> matches, Int32 maxResults)
    {
        foreach (ShareFile file in files)
        {
            if (matches.Count >= maxResults)
            {
                break;
            }
            if (file.Tth == null)
            {
                continue;
            }
            bool sizeMatches = query.MatchesSize(file.Size);
            if (!sizeMatches)
            {
                continue;
            }
            bool timeMatches = query.MatchesModified(file.ModifiedTicks);
            if (!timeMatches)
            {
                continue;
            }
            bool pathMatches = query.MatchesPath(file.LowerVirtualPath, false);
            if (!pathMatches)
            {
                continue;
            }
            matches.Add(ToMatch(file));
        }
    }

    /// <summary>
    /// Method that returns the bzip2 file list, building it again when the share changed.
    /// </summary>
    public Byte[] GetFileList()
    {
        lock (this._sync)
        {
            if (this._fileList != null && !this._fileListDirty)
            {
                return this._fileList;
            }
            this._fileList = FileListBuilder.Build(this._roots, this._cid, this._generator);
            this._fileListDirty = false;
            return this._fileList;
        }
    }

    /// <summary>
    /// Method that returns the partial file list of one shared folder, or null when the folder is not shared. See FileListBuilder.BuildPartial.
    /// </summary>
    public Byte[]? GetPartialFileList(String path, bool recursive)
    {
        lock (this._sync)
        {
            return FileListBuilder.BuildPartial(this._roots, this._cid, this._generator, path, recursive);
        }
    }

    /// <summary>
    /// Method that returns a snapshot of the shared root folders.
    /// </summary>
    public IReadOnlyList<ShareDirectory> GetRoots()
    {
        lock (this._sync)
        {
            return [.. this._roots];
        }
    }

    /// <summary>
    /// Method that unsubscribes from the hash manager and stops the timer.
    /// </summary>
    public void Dispose()
    {
        this._hasher.FileHashed -= this.OnFileHashed;
        this._changeTimer.Dispose();
        this._refreshLock.Dispose();
    }

    /// <summary>
    /// Method that builds the folder tree, applies stored hashes and swaps the new tree in.
    /// </summary>
    private void Scan(IReadOnlyList<SharedFolder> folders)
    {
        Dictionary<String, HashRecord> records = this._store.LoadAll();
        List<ShareDirectory> roots = [];
        List<ShareFile> allFiles = [];
        List<ShareDirectory> allDirectories = [];
        HashSet<String> usedNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (SharedFolder folder in folders)
        {
            bool exists = Directory.Exists(folder.Path);
            if (!exists)
            {
                AppLog.Warn($"Shared folder {folder.Path} does not exist");
                continue;
            }
            String baseName = folder.VirtualName.Length > 0 ? folder.VirtualName : Path.GetFileName(folder.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            String virtualName = MakeUniqueName(baseName, usedNames);
            ShareDirectory root = ScanDirectory(new DirectoryInfo(folder.Path), virtualName, virtualName, allFiles, allDirectories);
            roots.Add(root);
        }
        List<ShareFile> unhashed = [];
        Dictionary<String, ShareFile> byTth = new(StringComparer.Ordinal);
        Dictionary<String, ShareFile> byPath = new(StringComparer.Ordinal);
        foreach (ShareFile file in allFiles)
        {
            byPath[file.FullPath] = file;
            HashRecord? record = null;
            bool known = records.TryGetValue(file.FullPath, out record);
            bool isCurrent = known && record != null && record.Size == file.Size && record.ModifiedTicks == file.ModifiedTicks;
            if (!isCurrent || record == null)
            {
                unhashed.Add(file);
                continue;
            }
            file.Tth = record.Root;
            byTth[record.Root] = file;
        }
        lock (this._sync)
        {
            this._roots = roots;
            this._allFiles = allFiles;
            this._allDirectories = allDirectories;
            this._byTth = byTth;
            this._byPath = byPath;
            this._fileListDirty = true;
            this.ScannedFiles = allFiles.Count;
            this.RecalculateTotals();
        }
        foreach (ShareFile file in unhashed)
        {
            this._hasher.Enqueue(file.FullPath, file.Size);
        }
        HashSet<String> existing = [.. byPath.Keys];
        this._store.RemoveMissing(existing);
    }

    /// <summary>
    /// Method that scans one folder and its subfolders into a ShareDirectory.
    /// </summary>
    private static ShareDirectory ScanDirectory(DirectoryInfo info, String name, String virtualPath, List<ShareFile> allFiles, List<ShareDirectory> allDirectories)
    {
        ShareDirectory directory = new()
        {
            Name = name,
            VirtualPath = virtualPath,
            LowerVirtualPath = virtualPath.ToLowerInvariant(),
        };
        allDirectories.Add(directory);
        EnumerationOptions options = new()
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        };
        try
        {
            foreach (FileInfo file in info.EnumerateFiles("*", options))
            {
                bool isTemporary = file.Name.EndsWith(".dctmp", StringComparison.OrdinalIgnoreCase);
                if (isTemporary)
                {
                    continue;
                }
                String fileVirtualPath = $"{virtualPath}/{file.Name}";
                ShareFile shareFile = new()
                {
                    Name = file.Name,
                    FullPath = file.FullName,
                    VirtualPath = fileVirtualPath,
                    LowerVirtualPath = fileVirtualPath.ToLowerInvariant(),
                    Size = file.Length,
                    ModifiedTicks = file.LastWriteTimeUtc.Ticks,
                };
                directory.Files.Add(shareFile);
                allFiles.Add(shareFile);
            }
            foreach (DirectoryInfo child in info.EnumerateDirectories("*", options))
            {
                ShareDirectory childDirectory = ScanDirectory(child, child.Name, $"{virtualPath}/{child.Name}", allFiles, allDirectories);
                directory.Directories.Add(childDirectory);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Scanning {info.FullName} failed: {exception.Message}");
        }
        return directory;
    }

    /// <summary>
    /// Method that adds folders whose own name matches the query. A match in a parent folder name does not list the folder.
    /// </summary>
    private static void AddDirectoryMatches(List<ShareDirectory> directories, SearchQuery query, List<ShareMatch> matches, Int32 maxResults)
    {
        foreach (ShareDirectory directory in directories)
        {
            if (matches.Count >= maxResults)
            {
                return;
            }
            bool nameMatches = query.MatchesPath(directory.Name.ToLowerInvariant(), true);
            if (!nameMatches)
            {
                continue;
            }
            ShareMatch match = new()
            {
                VirtualPath = directory.VirtualPath,
                Size = directory.GetHashedSize(),
                IsDirectory = true,
            };
            matches.Add(match);
        }
    }

    /// <summary>
    /// Method that turns a shared file into a search match.
    /// </summary>
    private static ShareMatch ToMatch(ShareFile file)
    {
        return new ShareMatch
        {
            VirtualPath = file.VirtualPath,
            Size = file.Size,
            Tth = file.Tth ?? String.Empty,
        };
    }

    /// <summary>
    /// Method that appends a number to a virtual folder name that is already in use.
    /// </summary>
    private static String MakeUniqueName(String name, HashSet<String> usedNames)
    {
        String candidate = name.Length > 0 ? name : "Share";
        Int32 counter = 2;
        while (usedNames.Contains(candidate))
        {
            candidate = $"{name} ({counter})";
            counter++;
        }
        usedNames.Add(candidate);
        return candidate;
    }

    /// <summary>
    /// Method that stores the TTH of a file the hash manager finished.
    /// </summary>
    private void OnFileHashed(Object? sender, FileHashedEventArgs args)
    {
        lock (this._sync)
        {
            ShareFile? file = null;
            bool found = this._byPath.TryGetValue(args.Path, out file);
            if (!found || file == null)
            {
                return;
            }
            if (file.Size != args.Size || file.ModifiedTicks != args.ModifiedTicks)
            {
                return;
            }
            file.Tth = args.Root;
            this._byTth[args.Root] = file;
            this._fileListDirty = true;
            this.RecalculateTotals();
        }
        this.RaiseChangedSoon();
    }

    /// <summary>
    /// Method that sums the hashed files. The caller holds the lock.
    /// </summary>
    private void RecalculateTotals()
    {
        Int64 size = 0;
        Int32 count = 0;
        foreach (ShareFile file in this._allFiles)
        {
            if (file.Tth == null)
            {
                continue;
            }
            size += file.Size;
            count++;
        }
        this.TotalSize = size;
        this.TotalFiles = count;
    }

    /// <summary>
    /// Method that raises Changed after a short delay, so a burst of hashed files gives one event.
    /// </summary>
    private void RaiseChangedSoon()
    {
        this._changeTimer.Change(TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Method that raises Changed when the delay timer fires.
    /// </summary>
    private void OnChangeTimer(Object? state)
    {
        this.RaiseChanged();
    }

    /// <summary>
    /// Method that raises Changed.
    /// </summary>
    private void RaiseChanged()
    {
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Event raised when files were added, hashed or removed.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Total size of hashed files.
    /// </summary>
    public Int64 TotalSize { get; private set; }

    /// <summary>
    /// Number of hashed files.
    /// </summary>
    public Int32 TotalFiles { get; private set; }

    /// <summary>
    /// Number of files found by the last scan, hashed or not.
    /// </summary>
    public Int32 ScannedFiles { get; private set; }

    /// <summary>
    /// Whether a scan is running.
    /// </summary>
    public bool IsRefreshing { get; private set; }

    private readonly HashStore _store;
    private readonly HashManager _hasher;
    private readonly String _cid;
    private readonly String _generator;
    private readonly Lock _sync = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly Timer _changeTimer;
    private List<ShareDirectory> _roots = [];
    private List<ShareFile> _allFiles = [];
    private List<ShareDirectory> _allDirectories = [];
    private Dictionary<String, ShareFile> _byTth = new(StringComparer.Ordinal);
    private Dictionary<String, ShareFile> _byPath = new(StringComparer.Ordinal);
    private Byte[]? _fileList;
    private bool _fileListDirty = true;
}
