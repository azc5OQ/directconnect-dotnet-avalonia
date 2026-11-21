using Avalonia.Media;
using Avalonia.Media.Immutable;
using DcAvalonia.Core.Search;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that maps file names to a category with its icon, color and type name. The extension lists come from the search file types.
/// </summary>
public static class FileTypeCatalog
{
    /// <summary>
    /// Method that finds the category of a file from its extension.
    /// </summary>
    public static FileCategory GetCategory(String fileName)
    {
        String extension = Path.GetExtension(fileName).TrimStart('.');
        if (extension.Length == 0)
        {
            return FileCategory.File;
        }
        foreach ((SearchFileType type, FileCategory category) in _searchTypes)
        {
            bool matches = SearchFileTypes.GetExtensions(type).Contains(extension, StringComparer.OrdinalIgnoreCase);
            if (matches)
            {
                return category;
            }
        }
        return FileCategory.File;
    }

    /// <summary>
    /// Method that returns the icon resource key of a category.
    /// </summary>
    public static String GetIconKey(FileCategory category)
    {
        return category switch
        {
            FileCategory.Folder => "IconFolder",
            FileCategory.Video => "IconVideo",
            FileCategory.Audio => "IconAudio",
            FileCategory.Image => "IconImage",
            FileCategory.Archive => "IconArchive",
            FileCategory.Document => "IconDocument",
            FileCategory.Program => "IconProgram",
            _ => "IconFile",
        };
    }

    /// <summary>
    /// Method that returns the type name shown for a category.
    /// </summary>
    public static String GetTypeName(FileCategory category)
    {
        return category switch
        {
            FileCategory.Folder => "Folder",
            FileCategory.Video => "Video",
            FileCategory.Audio => "Audio",
            FileCategory.Image => "Image",
            FileCategory.Archive => "Archive",
            FileCategory.Document => "Document",
            FileCategory.Program => "Program",
            _ => "File",
        };
    }

    /// <summary>
    /// Method that returns the icon color of a category.
    /// </summary>
    public static IBrush GetBrush(FileCategory category)
    {
        return _brushes[(Int32)category];
    }

    /// <summary>
    /// Method that returns a faint version of the icon color, used behind large icons.
    /// </summary>
    public static IBrush GetBackground(FileCategory category)
    {
        return _backgrounds[(Int32)category];
    }

    /// <summary>
    /// Method that creates a brush from a color text with the given opacity.
    /// </summary>
    private static IBrush CreateBrush(String color, Double opacity)
    {
        return new ImmutableSolidColorBrush(Color.Parse(color), opacity);
    }

    private static readonly (SearchFileType Type, FileCategory Category)[] _searchTypes =
    [
        (SearchFileType.Video, FileCategory.Video),
        (SearchFileType.Audio, FileCategory.Audio),
        (SearchFileType.Picture, FileCategory.Image),
        (SearchFileType.Compressed, FileCategory.Archive),
        (SearchFileType.Document, FileCategory.Document),
        (SearchFileType.Executable, FileCategory.Program),
    ];

    // Same order as the FileCategory values.
    private static readonly String[] _colors = ["#E3A92B", "#E0607A", "#A97BE0", "#3FB0BF", "#D98A3D", "#4C8DFF", "#5DB36A", "#8A93A6"];
    private static readonly IBrush[] _brushes = _colors
        .Select(color => CreateBrush(color, 1))
        .ToArray();
    private static readonly IBrush[] _backgrounds = _colors
        .Select(color => CreateBrush(color, 0.16))
        .ToArray();
}
