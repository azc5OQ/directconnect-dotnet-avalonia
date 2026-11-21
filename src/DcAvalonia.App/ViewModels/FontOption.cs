using Avalonia.Media;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that pairs a font family name with its display name for the font selectors.
/// </summary>
public class FontOption
{
    /// <summary>
    /// Constructor that stores the family name and the display name.
    /// </summary>
    public FontOption(String name, String displayName)
    {
        this.Name = name;
        this.DisplayName = displayName;
    }

    /// <summary>
    /// Method that lists the installed font families after a first entry for the default.
    /// </summary>
    public static List<FontOption> CreateList(String defaultDisplayName)
    {
        List<FontOption> options = [new FontOption(String.Empty, defaultDisplayName)];
        IEnumerable<FontOption> installed = FontManager.Current.SystemFonts
            .Select(family => family.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(name => new FontOption(name, name));
        options.AddRange(installed);
        return options;
    }

    /// <summary>
    /// Method that finds the option with a family name, or the first option when the name is unknown.
    /// </summary>
    public static FontOption Find(IReadOnlyList<FontOption> options, String name)
    {
        FontOption? match = options.FirstOrDefault(option => String.Equals(option.Name, name, StringComparison.OrdinalIgnoreCase));
        return match ?? options[0];
    }

    /// <summary>
    /// Font family name. Empty means the default.
    /// </summary>
    public String Name { get; }

    /// <summary>
    /// Name shown in the selector.
    /// </summary>
    public String DisplayName { get; }
}
