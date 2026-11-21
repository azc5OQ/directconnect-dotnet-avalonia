using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that shows folder pickers, opens folders in the system file manager and copies text to the clipboard.
/// </summary>
public static class StorageService
{
    /// <summary>
    /// Message for a picked folder without a file path.
    /// </summary>
    public const String NoLocalPathMessage = "The picked folder has no file path the app can use. Choose a folder on the device storage.";

    /// <summary>
    /// Method that asks the user for a folder. It returns null when the user cancels,
    /// and an empty string when the picked folder has no file path the app can use.
    /// </summary>
    public static async Task<String?> PickFolderAsync(String title)
    {
        TopLevel? owner = StorageService.Owner;
        if (owner == null)
        {
            return null;
        }
        FolderPickerOpenOptions options = new()
        {
            Title = title,
            AllowMultiple = false,
        };
        IReadOnlyList<IStorageFolder> folders = await owner.StorageProvider.OpenFolderPickerAsync(options);
        if (folders.Count == 0)
        {
            return null;
        }
        return PlatformStorage.GetLocalPath(folders[0]) ?? String.Empty;
    }

    /// <summary>
    /// Method that asks the user for one file. It returns null when the user cancels.
    /// </summary>
    public static async Task<IStorageFile?> PickFileAsync(String title, String typeName, IReadOnlyList<String> patterns)
    {
        TopLevel? owner = StorageService.Owner;
        if (owner == null)
        {
            return null;
        }
        // Android filters by MIME type, and files without a known type arrive as application/octet-stream.
        FilePickerFileType fileType = new(typeName)
        {
            Patterns = patterns,
            MimeTypes = ["application/octet-stream"],
        };
        FilePickerOpenOptions options = new()
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [fileType, FilePickerFileTypes.All],
        };
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(options);
        return files.Count == 0 ? null : files[0];
    }

    /// <summary>
    /// Method that asks for a folder and copies the files into it. Android hands out a folder of the shared storage this way,
    /// which the app may write to. It returns null when the user cancels, otherwise the numbers of copied and failed files.
    /// </summary>
    public static async Task<(Int32 Copied, Int32 Failed)?> CopyFilesToFolderAsync(String title, IReadOnlyList<String> paths)
    {
        TopLevel? owner = StorageService.Owner;
        if (owner == null)
        {
            return null;
        }
        FolderPickerOpenOptions options = new()
        {
            Title = title,
            AllowMultiple = false,
        };
        IReadOnlyList<IStorageFolder> folders = await owner.StorageProvider.OpenFolderPickerAsync(options);
        if (folders.Count == 0)
        {
            return null;
        }
        IStorageFolder target = folders[0];
        Int32 copied = 0;
        Int32 failed = 0;
        foreach (String path in paths)
        {
            try
            {
                IStorageFile? file = await target.CreateFileAsync(Path.GetFileName(path));
                if (file == null)
                {
                    failed++;
                    continue;
                }
                await using Stream output = await file.OpenWriteAsync();
                await using FileStream input = File.OpenRead(path);
                await input.CopyToAsync(output);
                copied++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failed++;
                AppLog.Warn($"Copying {path} failed: {exception.Message}");
            }
        }
        return (copied, failed);
    }

    /// <summary>
    /// Method that opens a folder in the file manager of the operating system.
    /// </summary>
    public static void OpenFolder(String path)
    {
        try
        {
            ProcessStartInfo startInfo = new()
            {
                FileName = path,
                UseShellExecute = true,
            };
            Process.Start(startInfo);
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Opening folder {path} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that copies text to the clipboard.
    /// </summary>
    public static async Task CopyTextAsync(String text)
    {
        TopLevel? owner = StorageService.Owner;
        if (owner?.Clipboard == null)
        {
            return;
        }
        await owner.Clipboard.SetTextAsync(text);
    }

    /// <summary>
    /// Window that owns the pickers.
    /// </summary>
    public static TopLevel? Owner { get; set; }
}
