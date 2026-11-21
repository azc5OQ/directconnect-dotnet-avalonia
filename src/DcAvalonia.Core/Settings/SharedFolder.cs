namespace DcAvalonia.Core.Settings;

/// <summary>
/// Class that describes one local folder in the share and its name in the file list.
/// </summary>
public class SharedFolder
{
    /// <summary>
    /// Full local path of the folder.
    /// </summary>
    public String Path { get; set; } = String.Empty;

    /// <summary>
    /// Name of the folder as other users see it in the file list.
    /// </summary>
    public String VirtualName { get; set; } = String.Empty;
}
