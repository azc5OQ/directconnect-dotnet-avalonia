namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that resolves where the client keeps its files. On Windows, macOS and Linux everything stays in the folder of the program:
/// settings and other data in "data", downloads in "downloads". Nothing is written to the user profile,
/// so deleting the program folder removes the client completely.
/// </summary>
public static class AppPaths
{
    /// <summary>
    /// Name of the folder next to an AppImage file or a macOS app bundle that holds "data" and "downloads".
    /// These two package formats cannot be written to, so the files are kept beside the package.
    /// </summary>
    public const String PackageFolderName = "DcAvalonia-files";

    /// <summary>
    /// Method that returns the default data directory.
    /// </summary>
    public static String GetDefaultDataDirectory()
    {
        // A separate folder for development and for a second instance is set with this variable.
        String? overridePath = Environment.GetEnvironmentVariable("DCAVALONIA_DATA_DIR");
        bool status = String.IsNullOrWhiteSpace(overridePath);
        if (!status)
        {
            return overridePath!;
        }
        status = OperatingSystem.IsAndroid();
        if (status)
        {
            // An Android app can only write to its private storage. Android removes it with the app.
            String local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, AppPaths.ApplicationName);
        }
        return Path.Combine(AppPaths.GetStorageRoot(), "data");
    }

    /// <summary>
    /// Method that returns the default download directory.
    /// </summary>
    public static String GetDefaultDownloadDirectory()
    {
        String? overridePath = AppPaths.DownloadDirectoryOverride;
        bool hasOverride = !String.IsNullOrWhiteSpace(overridePath);
        if (hasOverride)
        {
            return overridePath!;
        }
        return Path.Combine(AppPaths.GetStorageRoot(), "downloads");
    }

    /// <summary>
    /// Method that returns the folder that holds the "data" and "downloads" folders of the running program.
    /// </summary>
    public static String GetStorageRoot()
    {
        return AppPaths.ResolveStorageRoot(AppContext.BaseDirectory, Environment.GetEnvironmentVariable("APPIMAGE"));
    }

    /// <summary>
    /// Method that finds the storage folder from the folder of the executable and from the path of the AppImage file, when the program runs from one.
    /// A program in a plain folder uses that folder. An AppImage and a macOS app bundle use a folder beside the package.
    /// </summary>
    public static String ResolveStorageRoot(String programDirectory, String? appImagePath)
    {
        bool isAppImage = !String.IsNullOrWhiteSpace(appImagePath);
        if (isAppImage)
        {
            // The AppImage runtime sets APPIMAGE to the full path of the .AppImage file. The program itself runs from a read-only mount.
            String imageFolder = Path.GetDirectoryName(Path.GetFullPath(appImagePath!)) ?? programDirectory;
            return Path.Combine(imageFolder, AppPaths.PackageFolderName);
        }
        String trimmed = programDirectory.TrimEnd('/', '\\');
        String normalized = trimmed.Replace('\\', '/');
        const String BundleSuffix = ".app/Contents/MacOS";
        bool isBundle = normalized.EndsWith(BundleSuffix, StringComparison.OrdinalIgnoreCase);
        if (isBundle)
        {
            // Writing inside "Name.app" would break its code signature, so the files go beside the bundle.
            String bundle = trimmed.Substring(0, trimmed.Length - "/Contents/MacOS".Length);
            String bundleFolder = Path.GetDirectoryName(bundle) ?? bundle;
            return Path.Combine(bundleFolder, AppPaths.PackageFolderName);
        }
        return trimmed;
    }

    /// <summary>
    /// Method that checks whether files can be created in a folder. It creates the folder when it is missing.
    /// </summary>
    public static bool CanWrite(String directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            String probe = Path.Combine(directory, $".dcavalonia-write-test-{Path.GetRandomFileName()}.tmp");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Download directory that replaces the default one. Android sets it to a folder in the private storage of the app.
    /// </summary>
    public static String? DownloadDirectoryOverride { get; set; }

    /// <summary>
    /// Name of the application folder inside the private storage on Android.
    /// </summary>
    public static String ApplicationName { get; } = "DcAvalonia";
}
