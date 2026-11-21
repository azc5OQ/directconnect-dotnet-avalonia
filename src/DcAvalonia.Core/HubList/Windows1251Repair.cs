using System.Text;

namespace DcAvalonia.Core.HubList;

/// <summary>
/// Class that repairs Cyrillic text that a hub list sends in a wrong form: the windows-1251 bytes of the text were read as
/// windows-1252 by the program that wrote the list, so "Россия" arrives as "Ðîññèÿ". The text is written back to windows-1252
/// bytes and read as windows-1251. This is done only when the result consists of Cyrillic words of a normal form,
/// so names written on purpose with accented Latin letters, such as "ÑêVëRmÎñÐ", stay unchanged.
/// </summary>
public static class Windows1251Repair
{
    /// <summary>
    /// Constructor that makes the windows code pages available, which .NET does not include by default.
    /// </summary>
    static Windows1251Repair()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _windows1252 = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        _windows1251 = Encoding.GetEncoding(1251, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    /// <summary>
    /// Method that returns the repaired text, or the text unchanged when it is not Cyrillic text read with the wrong code page.
    /// </summary>
    public static String Repair(String text)
    {
        Byte[]? bytes = GetWindows1252Bytes(text);
        if (bytes == null)
        {
            return text;
        }
        bool hasCyrillicByte = false;
        foreach (Byte value in bytes)
        {
            if (value >= 0xC0)
            {
                hasCyrillicByte = true;
                continue;
            }
            bool isAllowed = value < 0x80 || _allowedMiddleBytes.Contains(value);
            if (!isAllowed)
            {
                return text;
            }
        }
        if (!hasCyrillicByte)
        {
            return text;
        }
        String candidate = _windows1251.GetString(bytes);
        bool isPlausible = HasOnlyPlausibleWords(candidate);
        return isPlausible ? candidate : text;
    }

    /// <summary>
    /// Method that returns the windows-1252 bytes of the text, or null when the text has a character that windows-1252 does not have.
    /// Correct Cyrillic text ends here, because windows-1252 has no Cyrillic letters.
    /// </summary>
    private static Byte[]? GetWindows1252Bytes(String text)
    {
        try
        {
            return _windows1252.GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// Method that checks the words of the repaired text. Every word that has a Cyrillic letter must consist of Cyrillic letters only
    /// and be written in lower case, in upper case, or with an upper case first letter followed by lower case.
    /// At least one Cyrillic word must have two or more letters.
    /// </summary>
    private static bool HasOnlyPlausibleWords(String candidate)
    {
        bool hasLongWord = false;
        Int32 index = 0;
        while (index < candidate.Length)
        {
            if (!Char.IsLetter(candidate[index]))
            {
                index++;
                continue;
            }
            Int32 start = index;
            while (index < candidate.Length && Char.IsLetter(candidate[index]))
            {
                index++;
            }
            String word = candidate.Substring(start, index - start);
            bool hasCyrillic = word.Any(IsCyrillic);
            if (!hasCyrillic)
            {
                continue;
            }
            bool isOnlyCyrillic = word.All(IsCyrillic);
            if (!isOnlyCyrillic || !HasNormalCase(word))
            {
                return false;
            }
            hasLongWord = hasLongWord || word.Length >= 2;
        }
        return hasLongWord;
    }

    /// <summary>
    /// Method that checks whether a word is all lower case, all upper case, or an upper case letter followed by lower case.
    /// </summary>
    private static bool HasNormalCase(String word)
    {
        bool isAllLower = word.All(Char.IsLower);
        bool isAllUpper = word.All(Char.IsUpper);
        bool isCapitalized = Char.IsUpper(word[0]) && word.Skip(1).All(Char.IsLower);
        return isAllLower || isAllUpper || isCapitalized;
    }

    /// <summary>
    /// Method that checks whether a character is in the Unicode block for Cyrillic.
    /// </summary>
    private static bool IsCyrillic(Char value)
    {
        return value >= 'Ѐ' && value <= 'ӿ';
    }

    private static readonly Encoding _windows1252;
    private static readonly Encoding _windows1251;

    // Bytes 0x80 to 0xBF that windows-1251 uses for punctuation, symbols and the letters Ё ё, Є є, І і, Ї ї, Ґ ґ of Russian and Ukrainian.
    // Other bytes in this range, such as those of Serbian and Belarusian letters, are not repaired, because text in other code pages
    // read as windows-1252 (for example Chinese) produces them often.
    private static readonly HashSet<Byte> _allowedMiddleBytes =
    [
        0x85, 0x88, 0x91, 0x92, 0x93, 0x94, 0x96, 0x97, 0x99,
        0xA0, 0xA5, 0xA7, 0xA8, 0xA9, 0xAA, 0xAB, 0xAE, 0xAF,
        0xB0, 0xB1, 0xB2, 0xB3, 0xB4, 0xB5, 0xB7, 0xB8, 0xB9, 0xBA, 0xBB, 0xBF,
    ];
}
