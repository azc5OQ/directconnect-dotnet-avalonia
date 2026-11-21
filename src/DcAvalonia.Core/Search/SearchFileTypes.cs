namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that maps search file types to file extensions, using the DC++ lists.
/// </summary>
public static class SearchFileTypes
{
    /// <summary>
    /// Method that returns the extensions of a file type, or an empty list for types without extensions.
    /// </summary>
    public static IReadOnlyList<String> GetExtensions(SearchFileType type)
    {
        return type switch
        {
            SearchFileType.Audio => _audio,
            SearchFileType.Compressed => _compressed,
            SearchFileType.Document => _document,
            SearchFileType.Executable => _executable,
            SearchFileType.Picture => _picture,
            SearchFileType.Video => _video,
            _ => [],
        };
    }

    /// <summary>
    /// Method that finds the file type whose extension list equals the given list, used to read ADC searches.
    /// </summary>
    public static SearchFileType FromExtensions(IReadOnlyCollection<String> extensions)
    {
        if (extensions.Count == 0)
        {
            return SearchFileType.Any;
        }
        foreach (SearchFileType type in Enum.GetValues<SearchFileType>())
        {
            IReadOnlyList<String> known = GetExtensions(type);
            if (known.Count == 0)
            {
                continue;
            }
            bool isSame = extensions.All(extension => known.Contains(extension, StringComparer.OrdinalIgnoreCase));
            if (isSame)
            {
                return type;
            }
        }
        return SearchFileType.Any;
    }

    private static readonly String[] _audio = ["mp3", "mp2", "wav", "au", "rm", "mid", "sm", "flac", "ogg", "m4a", "wma", "aac", "ape", "opus"];
    private static readonly String[] _compressed = ["zip", "arj", "rar", "lzh", "gz", "z", "arc", "pak", "7z", "bz2", "xz", "tar", "tgz"];
    private static readonly String[] _document = ["doc", "docx", "txt", "wri", "pdf", "ps", "tex", "odt", "rtf", "xls", "xlsx", "ppt", "pptx", "epub", "md"];
    private static readonly String[] _executable = ["pm", "exe", "bat", "com", "msi", "apk", "dmg", "appimage", "deb", "rpm", "sh"];
    private static readonly String[] _picture = ["gif", "jpg", "jpeg", "bmp", "pcx", "png", "wmf", "psd", "webp", "tif", "tiff", "svg", "heic"];
    private static readonly String[] _video = ["mpg", "mpeg", "avi", "asf", "mov", "mkv", "mp4", "m4v", "wmv", "webm", "flv", "ogm", "ts", "vob"];
}
