using Avalonia.Threading;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that runs actions on the UI thread. Core events arrive on background threads and use it to reach the view models.
/// </summary>
public static class UiDispatcher
{
    /// <summary>
    /// Method that queues an action on the UI thread.
    /// </summary>
    public static void Post(Action action)
    {
        Dispatcher.UIThread.Post(action);
    }
}
