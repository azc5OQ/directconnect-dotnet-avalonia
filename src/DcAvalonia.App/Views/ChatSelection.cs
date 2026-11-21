using Avalonia.Controls;
using Avalonia.Input;
using DcAvalonia.App.Services;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that lets the user select several lines of a chat list and copy them: Ctrl+A selects every line, Ctrl+C copies
/// the selected lines, and the context menu of the list has both actions. The hub chat and the private chat use it.
/// </summary>
public static class ChatSelection
{
    /// <summary>
    /// Method that turns on the selection of several lines for a chat list and adds the keys and the context menu.
    /// </summary>
    public static void Attach(ListBox list)
    {
        list.SelectionMode = SelectionMode.Multiple;
        list.KeyDown += (sender, args) =>
        {
            bool isCopy = args.Key == Key.C && args.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (isCopy)
            {
                args.Handled = true;
                _ = CopySelectedAsync(list);
            }
        };
        MenuItem copy = new() { Header = "Copy", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control), };
        copy.Click += (sender, args) => _ = CopySelectedAsync(list);
        MenuItem selectAll = new() { Header = "Select all", InputGesture = new KeyGesture(Key.A, KeyModifiers.Control), };
        selectAll.Click += (sender, args) => list.SelectAll();
        list.ContextMenu = new ContextMenu { ItemsSource = new Object[] { copy, selectAll, }, };
    }

    /// <summary>
    /// Method that copies the selected lines to the clipboard in the order they have in the chat.
    /// </summary>
    private static async Task CopySelectedAsync(ListBox list)
    {
        if (list.SelectedItems == null || list.SelectedItems.Count == 0)
        {
            return;
        }
        HashSet<ChatLineViewModel> selected = list.SelectedItems
            .OfType<ChatLineViewModel>()
            .ToHashSet();
        IEnumerable<String> lines = list.Items
            .OfType<ChatLineViewModel>()
            .Where(selected.Contains)
            .Select(line => line.ClipboardText);
        await StorageService.CopyTextAsync(String.Join(Environment.NewLine, lines));
    }
}
