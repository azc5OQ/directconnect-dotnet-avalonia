using DcAvalonia.App.Views;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that holds the rearrange mode and the swappable areas currently on screen.
/// Areas register themselves, so a drag can find the area of the same group under the pointer.
/// </summary>
public static class LayoutService
{
    /// <summary>
    /// Method that adds an area that appeared on screen.
    /// </summary>
    public static void Register(SwapArea area)
    {
        _areas.Add(area);
    }

    /// <summary>
    /// Method that removes an area that left the screen.
    /// </summary>
    public static void Unregister(SwapArea area)
    {
        _areas.Remove(area);
    }

    /// <summary>
    /// Method that returns the registered areas of a group.
    /// </summary>
    public static IEnumerable<SwapArea> GetAreas(String group)
    {
        return _areas
            .Where(area => area.Group == group)
            .ToList();
    }

    /// <summary>
    /// Method that turns rearrange mode on or off and tells all areas.
    /// </summary>
    public static void SetRearranging(bool value)
    {
        if (LayoutService.IsRearranging == value)
        {
            return;
        }
        LayoutService.IsRearranging = value;
        LayoutService.RearrangingChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Method that tells all views to apply the layout from the settings again, used after a reset.
    /// </summary>
    public static void RaiseLayoutReset()
    {
        LayoutService.LayoutReset?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Event raised when rearrange mode turns on or off.
    /// </summary>
    public static event EventHandler? RearrangingChanged;

    /// <summary>
    /// Event raised after the layout was reset to the default.
    /// </summary>
    public static event EventHandler? LayoutReset;

    /// <summary>
    /// Whether rearrange mode is on.
    /// </summary>
    public static bool IsRearranging { get; private set; }

    private static readonly List<SwapArea> _areas = [];
}
