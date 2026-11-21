using Avalonia.Platform.Storage;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that knows which folders only this app can read and checks whether the app can write to a folder.
/// Android fills in its private and shared storage roots at start. Desktop systems have no storage that is private to one app.
/// </summary>
public static class PlatformStorage
{
    /// <summary>
    /// Method that checks whether a folder lies in the private storage of the app.
    /// </summary>
    public static bool IsPrivateFolder(String folder)
    {
        bool isEmpty = String.IsNullOrWhiteSpace(folder);
        if (isEmpty)
        {
            return false;
        }
        String full = folder.Trim().TrimEnd('/');
        foreach (String root in PlatformStorage.PrivateRoots)
        {
            String trimmedRoot = root.TrimEnd('/');
            bool inside = full == trimmedRoot || full.StartsWith($"{trimmedRoot}/", StringComparison.Ordinal);
            if (inside)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Method that returns the file path of a picked folder, or null when the folder has no file path the app can use.
    /// </summary>
    public static String? GetLocalPath(IStorageFolder folder)
    {
        String? local = folder.TryGetLocalPath();
        if (local != null)
        {
            return local;
        }
        // Android hands out picked folders as document addresses. Folders on the device storage map back to file paths.
        String? sharedRoot = PlatformStorage.SharedStorageRoot;
        if (sharedRoot == null)
        {
            return null;
        }
        String? mapped = DocumentUriPath.TryGetPath(folder.Path.OriginalString, sharedRoot);
        if (mapped == null)
        {
            AppLog.Warn($"The picked folder {folder.Path.OriginalString} has no file path");
        }
        return mapped;
    }

    /// <summary>
    /// Method that checks whether the app can create files in a folder. It asks for the storage permission first where the system needs one,
    /// creates the folder when it is missing, and writes and deletes a small test file.
    /// </summary>
    public static async Task<bool> CanWriteAsync(String folder)
    {
        bool isPrivate = PlatformStorage.IsPrivateFolder(folder);
        Func<Task<bool>>? requestAccess = PlatformStorage.RequestSharedStorageAccessAsync;
        if (!isPrivate && requestAccess != null)
        {
            bool granted = await requestAccess();
            if (!granted)
            {
                AppLog.Warn($"Storage permission for {folder} was refused");
                return false;
            }
        }
        return await Task.Run(() => PlatformStorage.TryWriteTestFile(folder));
    }

    /// <summary>
    /// Method that returns the message for a folder the app cannot write to.
    /// </summary>
    public static String GetWriteError(String folder)
    {
        String hint = PlatformStorage.HasPrivateStorage ? " Android lets the app write to its own storage and to folders inside Download and Documents." : String.Empty;
        return $"The app cannot write to {folder}.{hint}";
    }

    /// <summary>
    /// Method that creates the folder and writes and deletes a test file in it.
    /// </summary>
    private static bool TryWriteTestFile(String folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            String probe = Path.Combine(folder, $".dcavalonia-write-test-{Path.GetRandomFileName()}.tmp");
            File.WriteAllBytes(probe, [0]);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            AppLog.Warn($"The app cannot write to {folder}: {exception.Message}");
            return false;
        }
    }

    /// <summary>
    /// Whether the system gives the app a storage that other apps cannot read.
    /// </summary>
    public static bool HasPrivateStorage => PlatformStorage.PrivateRoots.Count > 0;

    /// <summary>
    /// Folders that only this app can read. Android sets them, other systems leave the list empty.
    /// </summary>
    public static IReadOnlyList<String> PrivateRoots { get; set; } = [];

    /// <summary>
    /// Root of the shared device storage that picked document folders map to. Android sets it.
    /// </summary>
    public static String? SharedStorageRoot { get; set; }

    /// <summary>
    /// Function that asks the user for permission to write to shared storage. Android 10 and older set it.
    /// </summary>
    public static Func<Task<bool>>? RequestSharedStorageAccessAsync { get; set; }
}
