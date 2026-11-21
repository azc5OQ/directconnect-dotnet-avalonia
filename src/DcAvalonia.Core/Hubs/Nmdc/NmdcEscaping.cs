using System.Text;

namespace DcAvalonia.Core.Hubs.Nmdc;

/// <summary>
/// Class that escapes and unescapes the '$' and '|' characters in NMDC text, the same way DC++ does.
/// </summary>
public static class NmdcEscaping
{
    /// <summary>
    /// Method that escapes text before it is sent. Existing entities get their '&amp;' escaped first, so they survive the round trip.
    /// </summary>
    public static String Escape(String text)
    {
        StringBuilder builder = new(text.Length + 16);
        for (Int32 index = 0; index < text.Length; index++)
        {
            Char character = text[index];
            if (character == '$')
            {
                builder.Append("&#36;");
                continue;
            }
            if (character == '|')
            {
                builder.Append("&#124;");
                continue;
            }
            if (character != '&')
            {
                builder.Append(character);
                continue;
            }
            bool isEntity = StartsWithEntity(text, index);
            builder.Append(isEntity ? "&amp;" : "&");
        }
        return builder.ToString();
    }

    /// <summary>
    /// Method that turns the escaped entities back into characters.
    /// </summary>
    public static String Unescape(String text)
    {
        bool hasEntity = text.Contains('&');
        if (!hasEntity)
        {
            return text;
        }
        return text
            .Replace("&#36;", "$")
            .Replace("&#124;", "|")
            .Replace("&amp;", "&");
    }

    /// <summary>
    /// Method that checks whether the text at the index starts one of the three entities NMDC uses.
    /// </summary>
    private static bool StartsWithEntity(String text, Int32 index)
    {
        ReadOnlySpan<Char> rest = text.AsSpan(index);
        bool status = rest.StartsWith("&amp;", StringComparison.Ordinal);
        if (status)
        {
            return true;
        }
        status = rest.StartsWith("&#36;", StringComparison.Ordinal);
        if (status)
        {
            return true;
        }
        return rest.StartsWith("&#124;", StringComparison.Ordinal);
    }
}
