using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that adds two behaviors to a DataGrid: a right click selects the row under the pointer before the context menu opens,
/// unless the row is already part of the selection, and a double click on a row runs an action with the row item.
/// </summary>
public static class DataGridHelper
{
    /// <summary>
    /// Method that attaches both behaviors. The action may be null when the grid has no double click action.
    /// </summary>
    public static void Attach(DataGrid grid, Action<Object>? onOpen)
    {
        grid.AddHandler(InputElement.PointerPressedEvent, (sender, args) => SelectRowUnderPointer(grid, args), RoutingStrategies.Tunnel);
        if (onOpen == null)
        {
            return;
        }
        grid.DoubleTapped += (sender, args) =>
        {
            DataGridRow? row = FindRow(args.Source);
            if (row?.DataContext == null)
            {
                return;
            }
            onOpen(row.DataContext);
        };
    }

    /// <summary>
    /// Method that selects the row under the pointer for a right click.
    /// </summary>
    private static void SelectRowUnderPointer(DataGrid grid, PointerPressedEventArgs args)
    {
        PointerPointProperties properties = args.GetCurrentPoint(grid).Properties;
        if (!properties.IsRightButtonPressed)
        {
            return;
        }
        DataGridRow? row = FindRow(args.Source);
        if (row?.DataContext == null)
        {
            return;
        }
        // A right click inside a multiple selection keeps it, so the context menu acts on all selected rows.
        bool isSelected = grid.SelectedItems.Contains(row.DataContext);
        if (isSelected)
        {
            return;
        }
        grid.SelectedItem = row.DataContext;
    }

    /// <summary>
    /// Method that finds the row that contains the event source.
    /// </summary>
    private static DataGridRow? FindRow(Object? source)
    {
        if (source is not Visual visual)
        {
            return null;
        }
        return visual as DataGridRow ?? visual.FindAncestorOfType<DataGridRow>();
    }
}
