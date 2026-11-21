using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia.Android;
using DcAvalonia.App.Services;

namespace DcAvalonia.App.AndroidHost;

/// <summary>
/// Class that shows the interface on Android. It is meant for tablets and shows the same layout as the desktop version.
/// Phones show it too, made smaller with the interface size in Settings.
/// </summary>
[Activity(
    Label = "DC++ Avalonia",
    Theme = "@style/DcTheme",
    Icon = "@mipmap/ic_launcher",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
[IntentFilter(
    [Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataSchemes = ["dchub", "nmdc", "nmdcs", "adc", "adcs", "magnet"])]
public class MainActivity : AvaloniaMainActivity
{
    /// <summary>
    /// Request code of the storage permission request.
    /// </summary>
    private const Int32 StoragePermissionRequest = 4101;

    /// <summary>
    /// Method that connects the storage permission request when the activity starts.
    /// </summary>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        PlatformStorage.RequestSharedStorageAccessAsync = this.RequestStorageAccessAsync;
        App.OpenLink(this.Intent?.DataString ?? String.Empty);
    }

    /// <summary>
    /// Method that opens a link another app hands over while the client already runs. The activity runs once (SingleTop),
    /// so the link arrives here instead of in a new activity.
    /// </summary>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        App.OpenLink(intent?.DataString ?? String.Empty);
    }

    /// <summary>
    /// Method that stores settings and the queue when the app goes to the background, since Android may end the process there.
    /// </summary>
    protected override void OnPause()
    {
        base.OnPause();
        App? app = Avalonia.Application.Current as App;
        app?.SaveState();
    }

    /// <summary>
    /// Method that passes the answer to the storage permission request on to the waiting task.
    /// </summary>
    public override void OnRequestPermissionsResult(Int32 requestCode, String[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != MainActivity.StoragePermissionRequest)
        {
            return;
        }
        TaskCompletionSource<bool>? pending = this._storageRequest;
        this._storageRequest = null;
        bool granted = grantResults.Length > 0 && grantResults[0] == Permission.Granted;
        pending?.TrySetResult(granted);
    }

    /// <summary>
    /// Method that asks for permission to write to shared storage. Android 11 and newer let the app create files
    /// in Download and Documents without it, so only older versions ask.
    /// </summary>
    private Task<bool> RequestStorageAccessAsync()
    {
        bool needsNoPermission = OperatingSystem.IsAndroidVersionAtLeast(30);
        if (needsNoPermission)
        {
            return Task.FromResult(true);
        }
        Permission state = this.CheckSelfPermission(Manifest.Permission.WriteExternalStorage);
        if (state == Permission.Granted)
        {
            return Task.FromResult(true);
        }
        this._storageRequest?.TrySetResult(false);
        TaskCompletionSource<bool> request = new();
        this._storageRequest = request;
        this.RequestPermissions([Manifest.Permission.WriteExternalStorage], MainActivity.StoragePermissionRequest);
        return request.Task;
    }

    private TaskCompletionSource<bool>? _storageRequest;
}
