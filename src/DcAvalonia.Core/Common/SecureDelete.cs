namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that deletes files so their content does not stay on the disk. Each file is overwritten with random bytes one to three times,
/// renamed to a random name and then deleted. The random bytes come from System.Random, since any random data replaces the content.
/// Solid state drives, copy-on-write file systems, snapshots and backups can keep older copies elsewhere, which overwriting cannot reach.
/// </summary>
public static class SecureDelete
{
    /// <summary>
    /// Fewest overwrite passes.
    /// </summary>
    public const Int32 MinimumPasses = 1;

    /// <summary>
    /// Most overwrite passes.
    /// </summary>
    public const Int32 MaximumPasses = 3;

    /// <summary>
    /// Overwrite passes used when nobody chose a number.
    /// </summary>
    public const Int32 DefaultPasses = 1;

    private const Int32 BufferSize = 1024 * 1024;
    private const Int32 RetryAttempts = 20;
    private const Int32 RetryDelayMilliseconds = 250;

    /// <summary>
    /// Method that overwrites a file with random bytes the given number of times, then deletes it under a random name.
    /// The callback receives the number of bytes written after each block, for progress. A missing file is not an error.
    /// </summary>
    public static void DeleteFile(String path, Int32 passes, Action<Int64>? onBytes)
    {
        FileInfo info = new(path);
        if (!info.Exists)
        {
            return;
        }
        if (info.IsReadOnly)
        {
            info.IsReadOnly = false;
        }
        Overwrite(path, passes, onBytes);
        using (FileStream stream = new(path, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            stream.SetLength(0);
            stream.Flush(true);
        }
        // A random name replaces the original name in the folder entry before the entry is removed.
        String folder = info.DirectoryName ?? Directory.GetCurrentDirectory();
        String hidden = Path.Combine(folder, Path.GetRandomFileName());
        File.Move(path, hidden);
        File.Delete(hidden);
    }

    /// <summary>
    /// Method that writes random bytes over the whole file the given number of times. The length of the file stays the same.
    /// </summary>
    public static void Overwrite(String path, Int32 passes, Action<Int64>? onBytes)
    {
        Int32 count = Math.Clamp(passes, MinimumPasses, MaximumPasses);
        Byte[] buffer = new Byte[BufferSize];
        using FileStream stream = new(path, FileMode.Open, FileAccess.Write, FileShare.None, BufferSize, FileOptions.WriteThrough);
        Int64 length = stream.Length;
        for (Int32 pass = 0; pass < count; pass++)
        {
            stream.Position = 0;
            Int64 remaining = length;
            while (remaining > 0)
            {
                Int32 chunk = (Int32)Math.Min(buffer.Length, remaining);
                Random.Shared.NextBytes(buffer.AsSpan(0, chunk));
                stream.Write(buffer, 0, chunk);
                remaining -= chunk;
                onBytes?.Invoke(chunk);
            }
            // Each pass goes to the drive before the next one starts, so no pass stays only in a cache.
            stream.Flush(true);
        }
    }

    /// <summary>
    /// Method that deletes a file like DeleteFile and tries again for a few seconds while another process or a stopping transfer holds it.
    /// </summary>
    public static async Task DeleteFileWithRetryAsync(String path, Int32 passes, Action<Int64>? onBytes, CancellationToken cancellationToken)
    {
        for (Int32 attempt = 1; attempt <= RetryAttempts; attempt++)
        {
            try
            {
                DeleteFile(path, passes, onBytes);
                return;
            }
            catch (IOException) when (attempt < RetryAttempts)
            {
                await Task.Delay(RetryDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Method that returns every file below a folder. A missing folder gives an empty list.
    /// </summary>
    public static List<String> ListFiles(String folder)
    {
        bool exists = Directory.Exists(folder);
        if (!exists)
        {
            return [];
        }
        return Directory
            .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToList();
    }

    /// <summary>
    /// Method that removes the empty folders below a folder, deepest first. The folder itself stays.
    /// </summary>
    public static void RemoveEmptyFolders(String root)
    {
        bool exists = Directory.Exists(root);
        if (!exists)
        {
            return;
        }
        List<String> folders = Directory
            .EnumerateDirectories(root, "*", SearchOption.AllDirectories)
            .OrderByDescending(folder => folder.Length)
            .ToList();
        foreach (String folder in folders)
        {
            bool isEmpty = !Directory.EnumerateFileSystemEntries(folder).Any();
            if (!isEmpty)
            {
                continue;
            }
            try
            {
                Directory.Delete(folder);
            }
            catch (IOException exception)
            {
                AppLog.Warn($"Removing the empty folder {folder} failed: {exception.Message}");
            }
        }
    }
}
