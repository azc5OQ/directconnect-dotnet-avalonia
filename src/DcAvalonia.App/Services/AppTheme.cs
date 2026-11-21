using Avalonia.Media;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that holds the colors of one UI theme.
/// </summary>
public class AppTheme
{
    /// <summary>
    /// Name shown in the settings.
    /// </summary>
    public required String Name { get; init; }

    /// <summary>
    /// Whether the theme is dark. It selects the Fluent light or dark base.
    /// </summary>
    public required bool IsDark { get; init; }

    /// <summary>
    /// Window background.
    /// </summary>
    public required Color Background { get; init; }

    /// <summary>
    /// Background of the navigation sidebar and the status bar.
    /// </summary>
    public required Color Sidebar { get; init; }

    /// <summary>
    /// Background of panels and lists.
    /// </summary>
    public required Color Surface { get; init; }

    /// <summary>
    /// Background of headers and alternate rows.
    /// </summary>
    public required Color SurfaceAlt { get; init; }

    /// <summary>
    /// Color of borders and separators.
    /// </summary>
    public required Color Border { get; init; }

    /// <summary>
    /// Main text color.
    /// </summary>
    public required Color TextPrimary { get; init; }

    /// <summary>
    /// Color of secondary text such as timestamps and captions.
    /// </summary>
    public required Color TextSecondary { get; init; }

    /// <summary>
    /// Accent color for selection, buttons and badges.
    /// </summary>
    public required Color Accent { get; init; }

    /// <summary>
    /// Background of chat lines that mention the local user.
    /// </summary>
    public required Color Mention { get; init; }

    /// <summary>
    /// Background of the selected navigation item.
    /// </summary>
    public required Color Selection { get; init; }

    /// <summary>
    /// Background of items under the pointer.
    /// </summary>
    public required Color Hover { get; init; }

    /// <summary>
    /// Color for connected states and finished transfers.
    /// </summary>
    public required Color Success { get; init; }

    /// <summary>
    /// Color for connecting states and warnings.
    /// </summary>
    public required Color Warning { get; init; }

    /// <summary>
    /// Color for errors.
    /// </summary>
    public required Color Error { get; init; }
}
