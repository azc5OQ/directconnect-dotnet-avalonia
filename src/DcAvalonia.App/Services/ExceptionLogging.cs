using DcAvalonia.Core.Common;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that writes unhandled exceptions to the log. The desktop and the Android entry points install it before the interface starts.
/// </summary>
public static class ExceptionLogging
{
    /// <summary>
    /// Method that logs unhandled exceptions and unobserved task exceptions.
    /// </summary>
    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (sender, eventArgs) =>
        {
            Exception? exception = eventArgs.ExceptionObject as Exception;
            AppLog.Error("Unhandled exception", exception ?? new InvalidOperationException("Unknown error"));
        };
        TaskScheduler.UnobservedTaskException += (sender, eventArgs) =>
        {
            AppLog.Error("Unobserved task exception", eventArgs.Exception);
            eventArgs.SetObserved();
        };
    }
}
