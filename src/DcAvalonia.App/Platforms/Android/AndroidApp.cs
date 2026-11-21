using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App.AndroidHost;

/// <summary>
/// Class that starts the Avalonia application on Android before the first activity opens.
/// </summary>
[Application]
public class AndroidApp : AvaloniaAndroidApplication<App>
{
    /// <summary>
    /// Constructor that Android calls when it creates the application object.
    /// </summary>
    public AndroidApp(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    /// <summary>
    /// Method that sets the download folder, the storage roots and the fonts before the interface starts.
    /// </summary>
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        ExceptionLogging.Install();
        // Downloads stay in the private storage of the app by default, which other apps cannot read. Copy to on the Downloads page copies files out.
        String? privateFolder = this.FilesDir?.AbsolutePath;
        if (privateFolder != null)
        {
            AppPaths.DownloadDirectoryOverride = Path.Combine(privateFolder, "Downloads");
        }
        List<String> privateRoots = [];
        String? dataFolder = this.DataDir?.AbsolutePath;
        if (dataFolder != null)
        {
            privateRoots.Add(dataFolder);
        }
        privateRoots.Add($"/data/data/{this.PackageName}");
        PlatformStorage.PrivateRoots = privateRoots;
        PlatformStorage.SharedStorageRoot = AndroidApp.FindSharedStorageRoot(this.GetExternalFilesDir(null)?.AbsolutePath);
        return base.CustomizeAppBuilder(builder)
            .WithInterFont();
    }

    /// <summary>
    /// Method that returns the root of the shared device storage from the external folder of the app,
    /// which lies at "root/Android/data/package/files".
    /// </summary>
    private static String? FindSharedStorageRoot(String? externalFilesFolder)
    {
        if (externalFilesFolder == null)
        {
            return null;
        }
        Int32 index = externalFilesFolder.IndexOf("/Android/data/", StringComparison.Ordinal);
        return index > 0 ? externalFilesFolder.Substring(0, index) : null;
    }
}
