using Avalonia.Interactivity;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that carries a swap request between two areas of the same group.
/// </summary>
public class SwapRequestedEventArgs : RoutedEventArgs
{
    /// <summary>
    /// Constructor that stores the group and the two area names.
    /// </summary>
    public SwapRequestedEventArgs(RoutedEvent routedEvent, String group, String sourceName, String targetName) : base(routedEvent)
    {
        this.Group = group;
        this.SourceName = sourceName;
        this.TargetName = targetName;
    }

    /// <summary>
    /// Group of the two areas, for example "main" or "hub".
    /// </summary>
    public String Group { get; }

    /// <summary>
    /// Name of the dragged area.
    /// </summary>
    public String SourceName { get; }

    /// <summary>
    /// Name of the area it was dropped on.
    /// </summary>
    public String TargetName { get; }
}
