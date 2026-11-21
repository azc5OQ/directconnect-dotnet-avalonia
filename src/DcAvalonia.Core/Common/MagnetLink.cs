using System.Globalization;

namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that parses and builds magnet links with a Tiger tree hash, as used on the DC network.
/// </summary>
public class MagnetLink
{
    private const String Prefix = "magnet:?";
    private const String TigerUrn = "urn:tree:tiger:";

    /// <summary>
    /// Method that parses a magnet link and returns null when it has no valid TTH.
    /// </summary>
    public static MagnetLink? Parse(String text)
    {
        bool status = text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
        if (!status)
        {
            return null;
        }
        String query = text.Substring(Prefix.Length);
        MagnetLink link = new();
        foreach (String pair in query.Split('&'))
        {
            Int32 separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }
            String key = pair.Substring(0, separator).ToLowerInvariant();
            String value = Uri.UnescapeDataString(pair.Substring(separator + 1).Replace('+', ' '));
            ApplyParameter(link, key, value);
        }
        status = Base32.IsValid(link.Tth, TigerHash.HashSize);
        if (!status)
        {
            return null;
        }
        return link;
    }

    /// <summary>
    /// Method that builds a magnet link from a TTH, a file name and a size.
    /// </summary>
    public static String Build(String tth, String name, Int64 size)
    {
        String escapedName = Uri.EscapeDataString(name);
        return $"{Prefix}xt={TigerUrn}{tth}&xl={size.ToString(CultureInfo.InvariantCulture)}&dn={escapedName}";
    }

    /// <summary>
    /// Method that copies one magnet parameter into the link.
    /// </summary>
    private static void ApplyParameter(MagnetLink link, String key, String value)
    {
        if (key == "xt")
        {
            bool isTiger = value.StartsWith(TigerUrn, StringComparison.OrdinalIgnoreCase);
            if (isTiger)
            {
                link.Tth = value.Substring(TigerUrn.Length).ToUpperInvariant();
            }
            return;
        }
        if (key == "dn")
        {
            link.Name = value;
            return;
        }
        if (key != "xl")
        {
            return;
        }
        Int64 size = 0;
        bool status = Int64.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
        if (status)
        {
            link.Size = size;
        }
    }

    /// <summary>
    /// Tiger tree hash in base32.
    /// </summary>
    public String Tth { get; set; } = String.Empty;

    /// <summary>
    /// Display name of the file.
    /// </summary>
    public String Name { get; set; } = String.Empty;

    /// <summary>
    /// File size in bytes, or zero when the link has no size.
    /// </summary>
    public Int64 Size { get; set; }
}
