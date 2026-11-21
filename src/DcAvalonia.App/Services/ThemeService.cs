using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using DcAvalonia.Core.Settings;
using SukiUI;
using SukiUI.Models;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that holds the theme catalog and applies a theme, the accent color, the density and the chat font size at runtime.
/// Views use the brush keys through DynamicResource, so a change shows at once. A new theme is one new entry in the catalog.
/// </summary>
public static class ThemeService
{
    /// <summary>
    /// Method that applies the appearance settings to the running application.
    /// </summary>
    public static void Apply(AppSettings settings)
    {
        Application? application = Application.Current;
        if (application == null)
        {
            return;
        }
        AppTheme theme = Find(settings.Theme);
        Color accent = theme.Accent;
        Color parsedAccent = default;
        bool hasCustomAccent = Color.TryParse(settings.AccentColor, out parsedAccent);
        if (hasCustomAccent)
        {
            accent = parsedAccent;
        }
        ThemeVariant variant = theme.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        application.RequestedThemeVariant = variant;
        ApplyFluentPalette(application, theme, accent, variant, settings.Density);
        ApplySukiColors(application, accent, variant);
        SetBrush(application, "AppBackgroundBrush", theme.Background);
        SetBrush(application, "SidebarBrush", theme.Sidebar);
        SetBrush(application, "SurfaceBrush", theme.Surface);
        SetBrush(application, "SurfaceAltBrush", theme.SurfaceAlt);
        SetBrush(application, "AppBorderBrush", theme.Border);
        SetBrush(application, "TextPrimaryBrush", theme.TextPrimary);
        SetBrush(application, "TextSecondaryBrush", theme.TextSecondary);
        SetBrush(application, "AccentBrush", accent);
        SetBrush(application, "AccentForegroundBrush", GetContrastColor(accent));
        SetBrush(application, "MentionBrush", theme.Mention);
        SetBrush(application, "SelectionBrush", theme.Selection);
        SetBrush(application, "HoverBrush", theme.Hover);
        SetBrush(application, "SuccessBrush", theme.Success);
        SetBrush(application, "WarningBrush", theme.Warning);
        SetBrush(application, "ErrorBrush", theme.Error);
        application.Resources["ChatFontSize"] = settings.ChatFontSize;
        application.Resources["LogBackgroundColor"] = theme.Sidebar;
        Double scale = Math.Clamp(settings.UiScale, 0.5, 2);
        application.Resources["UiScaleTransform"] = new ScaleTransform(scale, scale);
        FontFamily uiFont = settings.UiFont.Length > 0 ? new FontFamily(settings.UiFont) : FontFamily.Default;
        FontFamily chatFont = settings.ChatFont.Length > 0 ? new FontFamily(settings.ChatFont) : uiFont;
        application.Resources["AppFontFamily"] = uiFont;
        application.Resources["ChatFontFamily"] = chatFont;
        ThemeService.IsDark = theme.IsDark;
        ThemeService.ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Method that finds a theme by name. An unknown name gives the first theme.
    /// </summary>
    public static AppTheme Find(String name)
    {
        AppTheme? theme = ThemeService.Themes.FirstOrDefault(candidate => candidate.Name == name);
        return theme ?? ThemeService.Themes[0];
    }

    /// <summary>
    /// Method that sets the accent, window color and density of the Fluent controls.
    /// </summary>
    private static void ApplyFluentPalette(Application application, AppTheme theme, Color accent, ThemeVariant variant, String density)
    {
        FluentTheme? fluent = application.Styles
            .OfType<FluentTheme>()
            .FirstOrDefault();
        if (fluent == null)
        {
            return;
        }
        ColorPaletteResources? palette = null;
        bool found = fluent.Palettes.TryGetValue(variant, out palette);
        if (found && palette != null)
        {
            palette.Accent = accent;
            palette.RegionColor = theme.Background;
            palette.BaseHigh = theme.TextPrimary;
            palette.AltHigh = theme.Surface;
            palette.ErrorText = theme.Error;
        }
        fluent.DensityStyle = density == "Compact" ? DensityStyle.Compact : DensityStyle.Normal;
    }

    /// <summary>
    /// Method that gives SukiUI the light or dark base and the accent color, when SukiUI is the control style.
    /// </summary>
    private static void ApplySukiColors(Application application, Color accent, ThemeVariant variant)
    {
        bool usesSuki = application.Styles
            .OfType<SukiTheme>()
            .Any();
        if (!usesSuki)
        {
            return;
        }
        SukiTheme suki = SukiTheme.GetInstance(application);
        suki.ChangeBaseTheme(variant);
        SukiColorTheme colors = new("DC++ Avalonia", accent, accent);
        suki.AddColorTheme(colors);
        suki.ChangeColorTheme(colors);
    }

    /// <summary>
    /// Method that stores a solid color brush in the application resources.
    /// </summary>
    private static void SetBrush(Application application, String key, Color color)
    {
        application.Resources[key] = new SolidColorBrush(color);
    }

    /// <summary>
    /// Method that returns black or white, whichever reads better on the given color.
    /// </summary>
    private static Color GetContrastColor(Color color)
    {
        Double luminance = (0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B);
        return luminance > 160 ? Colors.Black : Colors.White;
    }

    /// <summary>
    /// Event raised after a theme was applied.
    /// </summary>
    public static event EventHandler? ThemeChanged;

    /// <summary>
    /// Whether the applied theme is dark.
    /// </summary>
    public static bool IsDark { get; private set; } = true;

    /// <summary>
    /// Available themes.
    /// </summary>
    public static IReadOnlyList<AppTheme> Themes { get; } =
    [
        new AppTheme
        {
            Name = "Dark",
            IsDark = true,
            Background = Color.Parse("#1E1F22"),
            Sidebar = Color.Parse("#17181B"),
            Surface = Color.Parse("#25272B"),
            SurfaceAlt = Color.Parse("#2D2F34"),
            Border = Color.Parse("#383B41"),
            TextPrimary = Color.Parse("#E6E7E9"),
            TextSecondary = Color.Parse("#9AA0A8"),
            Accent = Color.Parse("#4C8DFF"),
            Mention = Color.Parse("#3B3420"),
            Selection = Color.Parse("#2C3E5C"),
            Hover = Color.Parse("#2A2C31"),
            Success = Color.Parse("#4CC27A"),
            Warning = Color.Parse("#E0A43A"),
            Error = Color.Parse("#EF5B5B"),
        },
        new AppTheme
        {
            Name = "Light",
            IsDark = false,
            Background = Color.Parse("#F6F7F9"),
            Sidebar = Color.Parse("#ECEEF2"),
            Surface = Color.Parse("#FFFFFF"),
            SurfaceAlt = Color.Parse("#F1F3F6"),
            Border = Color.Parse("#D8DCE2"),
            TextPrimary = Color.Parse("#1F2328"),
            TextSecondary = Color.Parse("#5F6670"),
            Accent = Color.Parse("#2563EB"),
            Mention = Color.Parse("#FFF3D1"),
            Selection = Color.Parse("#DCE6FB"),
            Hover = Color.Parse("#E4E7EC"),
            Success = Color.Parse("#1A7F37"),
            Warning = Color.Parse("#B07800"),
            Error = Color.Parse("#CF222E"),
        },
        new AppTheme
        {
            Name = "Dark High Contrast",
            IsDark = true,
            Background = Color.Parse("#000000"),
            Sidebar = Color.Parse("#000000"),
            Surface = Color.Parse("#0A0A0A"),
            SurfaceAlt = Color.Parse("#161616"),
            Border = Color.Parse("#BFBFBF"),
            TextPrimary = Color.Parse("#FFFFFF"),
            TextSecondary = Color.Parse("#E0E0E0"),
            Accent = Color.Parse("#FFD400"),
            Mention = Color.Parse("#403500"),
            Selection = Color.Parse("#1B3E91"),
            Hover = Color.Parse("#222222"),
            Success = Color.Parse("#3DF53D"),
            Warning = Color.Parse("#FFD400"),
            Error = Color.Parse("#FF6060"),
        },
        new AppTheme
        {
            Name = "Nord",
            IsDark = true,
            Background = Color.Parse("#2E3440"),
            Sidebar = Color.Parse("#272C36"),
            Surface = Color.Parse("#3B4252"),
            SurfaceAlt = Color.Parse("#434C5E"),
            Border = Color.Parse("#4C566A"),
            TextPrimary = Color.Parse("#ECEFF4"),
            TextSecondary = Color.Parse("#A9B1C0"),
            Accent = Color.Parse("#88C0D0"),
            Mention = Color.Parse("#4A4536"),
            Selection = Color.Parse("#3E4F66"),
            Hover = Color.Parse("#353C4A"),
            Success = Color.Parse("#A3BE8C"),
            Warning = Color.Parse("#EBCB8B"),
            Error = Color.Parse("#BF616A"),
        },
        new AppTheme
        {
            Name = "Solarized Light",
            IsDark = false,
            Background = Color.Parse("#FDF6E3"),
            Sidebar = Color.Parse("#EEE8D5"),
            Surface = Color.Parse("#FFFBF0"),
            SurfaceAlt = Color.Parse("#F5EFDC"),
            Border = Color.Parse("#DDD6C1"),
            TextPrimary = Color.Parse("#073642"),
            TextSecondary = Color.Parse("#657B83"),
            Accent = Color.Parse("#268BD2"),
            Mention = Color.Parse("#F5E6B8"),
            Selection = Color.Parse("#DCE9EF"),
            Hover = Color.Parse("#F1EAD6"),
            Success = Color.Parse("#859900"),
            Warning = Color.Parse("#B58900"),
            Error = Color.Parse("#DC322F"),
        },
    ];
}
