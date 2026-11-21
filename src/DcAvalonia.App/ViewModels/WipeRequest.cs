namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that describes one secure delete for the wipe dialog: what the dialog says, which files go and what happens around it.
/// </summary>
public sealed class WipeRequest
{
    /// <summary>
    /// Dialog title.
    /// </summary>
    public required String Title { get; init; }

    /// <summary>
    /// Sentence that says what will be deleted.
    /// </summary>
    public required String Description { get; init; }

    /// <summary>
    /// Function that lists the files to wipe. It runs when the user confirms, so the list is current.
    /// </summary>
    public required Func<IReadOnlyList<String>> Files { get; init; }

    /// <summary>
    /// Folder whose empty subfolders are removed after the wipe, or null.
    /// </summary>
    public String? TidyFolder { get; init; }

    /// <summary>
    /// Whether the dialog offers to wipe the file lists of browsed users too.
    /// </summary>
    public bool OffersFileLists { get; init; }

    /// <summary>
    /// Action that runs after the user confirms and before the first file is wiped, or null.
    /// </summary>
    public Action? BeforeWipe { get; init; }

    /// <summary>
    /// Action that runs after the wipe, or null.
    /// </summary>
    public Action? AfterWipe { get; init; }
}
