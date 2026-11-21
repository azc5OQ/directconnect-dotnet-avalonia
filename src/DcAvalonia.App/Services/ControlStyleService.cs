using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using DcAvalonia.App.Themes.Aero;
using SukiUI;
using SukiUI.Enums;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that picks the control style: the shape and look of buttons, lists, fields and other controls.
/// Fluent comes with Avalonia, SukiUI is a separate theme and Aero is a port of the Windows 7 look. The style is set once at start, before the first window opens,
/// because controls take their templates when they are created.
/// </summary>
public static class ControlStyleService
{
    /// <summary>
    /// Name of the default control style.
    /// </summary>
    public const String Fluent = "Fluent";

    /// <summary>
    /// Name of the SukiUI control style.
    /// </summary>
    public const String Suki = "SukiUI";

    /// <summary>
    /// Name of the Aero control style.
    /// </summary>
    public const String Aero = "Aero";

    /// <summary>
    /// Method that replaces the Fluent theme with the chosen control style. Unknown names keep Fluent.
    /// </summary>
    public static void Apply(String style)
    {
        Application? application = Application.Current;
        bool known = style == Suki || style == Aero;
        if (application == null || !known)
        {
            return;
        }
        FluentTheme? fluent = application.Styles
            .OfType<FluentTheme>()
            .FirstOrDefault();
        if (fluent == null)
        {
            return;
        }
        Int32 index = application.Styles.IndexOf(fluent);
        application.Styles.RemoveAt(index);
        if (style == Aero)
        {
            // The Aero theme holds its own Fluent theme for the controls it does not restyle, such as the table.
            application.Styles.Insert(index, new AeroTheme());
            ControlStyleService.Current = Aero;
            return;
        }
        application.Styles.Insert(index, new SukiTheme
        {
            ThemeColor = SukiColor.Blue,
        });
        // SukiUI brings its own table style, so the Fluent table style would only cover it.
        IStyle? dataGridFluent = application.Styles
            .OfType<StyleInclude>()
            .FirstOrDefault(include => include.Source?.OriginalString.Contains("Avalonia.Controls.DataGrid", StringComparison.Ordinal) == true);
        if (dataGridFluent != null)
        {
            application.Styles.Remove(dataGridFluent);
        }
        ControlStyleService.Current = Suki;
    }

    /// <summary>
    /// Control styles offered in Settings.
    /// </summary>
    public static IReadOnlyList<String> Names { get; } = [Fluent, Suki, Aero];

    /// <summary>
    /// Control style in use since the start.
    /// </summary>
    public static String Current { get; private set; } = Fluent;
}
