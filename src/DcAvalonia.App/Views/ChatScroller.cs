using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that keeps a chat list at its newest line. It only scrolls when the user has not scrolled up to read older lines.
/// </summary>
public static class ChatScroller
{
    /// <summary>
    /// Method that scrolls the list to the end after the next layout pass.
    /// </summary>
    public static void ScrollToEndLater(ListBox list, bool force)
    {
        ScrollViewer? viewer = list.FindDescendantOfType<ScrollViewer>();
        bool wasAtEnd = viewer == null || viewer.Offset.Y + viewer.Viewport.Height >= viewer.Extent.Height - 48;
        if (!force && !wasAtEnd)
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            ScrollViewer? current = list.FindDescendantOfType<ScrollViewer>();
            current?.ScrollToEnd();
        }, DispatcherPriority.Background);
    }
}
