using System.Diagnostics;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that bounds desktop shutdown even when saving or cleanup stops responding.
/// </summary>
internal static class DesktopShutdown
{
    /// <summary>
    /// Method that starts one exit deadline before the main window saves its state.
    /// </summary>
    public static void Begin()
    {
        if (Interlocked.Exchange(ref _requested, 1) != 0)
        {
            return;
        }

        // A separate thread keeps the deadline independent of the UI and thread pool.
        Thread watchdog = new(() =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(8));
            using Process process = Process.GetCurrentProcess();
            process.Kill();
        })
        {
            IsBackground = true,
            Name = "Desktop shutdown watchdog",
        };
        watchdog.Start();
    }

    /// <summary>
    /// Method that exits after the desktop lifetime ends so remaining threads cannot keep the client alive.
    /// </summary>
    public static void Complete()
    {
        if (Volatile.Read(ref _requested) != 0)
        {
            Environment.Exit(0);
        }
    }

    private static Int32 _requested;
}
