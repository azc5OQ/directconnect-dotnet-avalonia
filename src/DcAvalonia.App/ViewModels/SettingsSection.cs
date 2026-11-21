namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that names one section in the section list of a settings page.
/// </summary>
public class SettingsSection
{
    /// <summary>
    /// Constructor that stores the title and the icon key.
    /// </summary>
    public SettingsSection(String title, String iconKey)
    {
        this.Title = title;
        this.IconKey = iconKey;
    }

    /// <summary>
    /// Method that returns the title, which screen readers announce for the list item.
    /// </summary>
    public override String ToString()
    {
        return this.Title;
    }

    /// <summary>
    /// Section title in the list.
    /// </summary>
    public String Title { get; }

    /// <summary>
    /// Resource key of the section icon.
    /// </summary>
    public String IconKey { get; }
}
