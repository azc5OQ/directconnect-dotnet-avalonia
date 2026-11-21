namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that recognizes folders that should not be shared by mistake, such as a drive root, the home folder or folders with keys.
/// </summary>
public static class ShareSafety
{
    /// <summary>
    /// Method that returns a warning for a folder, or an empty text when the folder looks safe to share.
    /// </summary>
    public static String GetWarning(String path, String dataDirectory)
    {
        String normalized = Normalize(path);
        String? root = Path.GetPathRoot(normalized);
        bool isRoot = root != null && String.Equals(Normalize(root), normalized, StringComparison.OrdinalIgnoreCase);
        if (isRoot)
        {
            return "This is the root of a drive. Every file on it would be shared.";
        }
        // The data folder is inside the program folder, so a folder that contains it would share the settings too.
        bool isData = IsSameOrInside(normalized, dataDirectory) || IsSameOrInside(Normalize(dataDirectory), normalized);
        if (isData)
        {
            return "This folder holds the settings of this client, including hub passwords.";
        }
        String home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        bool isHome = IsSame(normalized, home);
        if (isHome)
        {
            return "This is your home folder. It holds personal files, settings and keys.";
        }
        bool isKeyFolder = normalized.Contains($"{Path.DirectorySeparatorChar}.ssh", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains($"{Path.DirectorySeparatorChar}.gnupg", StringComparison.OrdinalIgnoreCase);
        if (isKeyFolder)
        {
            return "This folder holds private keys.";
        }
        foreach (Environment.SpecialFolder folder in _personalFolders)
        {
            String personal = Environment.GetFolderPath(folder);
            bool matches = personal.Length > 0 && IsSame(normalized, personal);
            if (matches)
            {
                return "This folder usually holds personal files.";
            }
        }
        foreach (String system in GetSystemFolders())
        {
            bool matches = IsSameOrInside(normalized, system);
            if (matches)
            {
                return "This is a system folder.";
            }
        }
        return String.Empty;
    }

    /// <summary>
    /// Method that lists the system folders of the current operating system.
    /// </summary>
    private static IEnumerable<String> GetSystemFolders()
    {
        bool isWindows = OperatingSystem.IsWindows();
        if (isWindows)
        {
            return new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            }.Where(folder => folder.Length > 0);
        }
        return ["/etc", "/usr", "/bin", "/sbin", "/var", "/boot", "/proc", "/sys", "/System", "/Library", "/private"];
    }

    /// <summary>
    /// Method that checks whether two paths name the same folder.
    /// </summary>
    private static bool IsSame(String normalized, String other)
    {
        return String.Equals(normalized, Normalize(other), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Method that checks whether a path is a folder or lies inside it.
    /// </summary>
    private static bool IsSameOrInside(String normalized, String folder)
    {
        String normalizedFolder = Normalize(folder);
        if (normalizedFolder.Length == 0)
        {
            return false;
        }
        bool same = String.Equals(normalized, normalizedFolder, StringComparison.OrdinalIgnoreCase);
        if (same)
        {
            return true;
        }
        return normalized.StartsWith($"{normalizedFolder}{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Method that turns a path into its full form without a trailing separator.
    /// </summary>
    private static String Normalize(String path)
    {
        if (path.Length == 0)
        {
            return String.Empty;
        }
        String full = Path.GetFullPath(path);
        String trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed.Length == 0 ? full : trimmed;
    }

    private static readonly Environment.SpecialFolder[] _personalFolders =
    [
        Environment.SpecialFolder.Desktop,
        Environment.SpecialFolder.MyDocuments,
        Environment.SpecialFolder.ApplicationData,
        Environment.SpecialFolder.LocalApplicationData,
        Environment.SpecialFolder.MyPictures,
    ];
}
