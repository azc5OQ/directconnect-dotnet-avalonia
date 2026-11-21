namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that pairs an NMDC text encoding setting value with its display name for encoding selectors.
/// </summary>
public class EncodingOption
{
    /// <summary>
    /// Constructor that stores the setting value and the display name.
    /// </summary>
    public EncodingOption(String name, String displayName)
    {
        this.Name = name;
        this.DisplayName = displayName;
    }

    /// <summary>
    /// Method that finds the option with a setting value, or the first option when the value is unknown.
    /// </summary>
    public static EncodingOption Find(IReadOnlyList<EncodingOption> options, String name)
    {
        EncodingOption? match = options.FirstOrDefault(option => String.Equals(option.Name, name, StringComparison.OrdinalIgnoreCase));
        return match ?? options[0];
    }

    /// <summary>
    /// Setting value: "auto", an encoding name, or empty for the default from the settings.
    /// </summary>
    public String Name { get; }

    /// <summary>
    /// Name shown in the selector.
    /// </summary>
    public String DisplayName { get; }

    /// <summary>
    /// Encodings for the settings and the hub header.
    /// </summary>
    public static IReadOnlyList<EncodingOption> All { get; } =
    [
        new EncodingOption("auto", "Automatic"),
        new EncodingOption("utf-8", "UTF-8"),
        new EncodingOption("windows-1250", "Central European (windows-1250)"),
        new EncodingOption("windows-1251", "Cyrillic (windows-1251)"),
        new EncodingOption("windows-1252", "Western (windows-1252)"),
        new EncodingOption("iso-8859-2", "Central European (iso-8859-2)"),
        new EncodingOption("koi8-r", "Cyrillic (KOI8-R)"),
    ];

    /// <summary>
    /// Encodings for a favorite hub, with the default from the settings first.
    /// </summary>
    public static IReadOnlyList<EncodingOption> WithDefault { get; } = [new EncodingOption(String.Empty, "Default from settings"), .. All];
}
