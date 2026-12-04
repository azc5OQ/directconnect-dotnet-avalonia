using Avalonia;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App;

/// <summary>
/// Class that starts the Avalonia application on the desktop. Android starts it from Platforms/Android instead.
/// </summary>
internal class Program
{
    /// <summary>
    /// Method that installs the global exception logging and starts the desktop lifetime. When a copy of the client already runs on the
    /// same data folder, the link from the command line (or an empty line, which brings that window to the front) is handed to it,
    /// and this start ends, since two copies would write the same files.
    /// </summary>
    [STAThread]
    private static void Main(String[] args)
    {
        ExceptionLogging.Install();
        String link = args.FirstOrDefault(argument => DcLink.Parse(argument) != null) ?? String.Empty;
        String dataDirectory = AppPaths.GetDefaultDataDirectory();
        bool isHandedOver = LinkPipe.TrySend(dataDirectory, link, TimeSpan.FromMilliseconds(1500));
        if (isHandedOver)
        {
            return;
        }
        App.OpenLink(link);
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            DesktopShutdown.Complete();
        }
    }

    /// <summary>
    /// Method that configures Avalonia. The visual designer calls it too.
    /// </summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
    }
}
