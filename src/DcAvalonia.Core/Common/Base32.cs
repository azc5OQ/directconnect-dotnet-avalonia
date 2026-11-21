using System.Text;

namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that encodes and decodes RFC 4648 base32 without padding, as used for TTH, CID and PID values.
/// </summary>
public static class Base32
{
    private const String Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>
    /// Method that encodes bytes to an upper case base32 string without padding.
    /// </summary>
    public static String Encode(ReadOnlySpan<Byte> data)
    {
        StringBuilder builder = new((data.Length * 8 + 4) / 5);
        Int32 buffer = 0;
        Int32 bitCount = 0;
        foreach (Byte value in data)
        {
            buffer = (buffer << 8) | value;
            bitCount += 8;
            while (bitCount >= 5)
            {
                bitCount -= 5;
                builder.Append(Alphabet[(buffer >> bitCount) & 31]);
            }
        }
        if (bitCount > 0)
        {
            builder.Append(Alphabet[(buffer << (5 - bitCount)) & 31]);
        }
        return builder.ToString();
    }

    /// <summary>
    /// Method that decodes a base32 string. Lower case letters and trailing padding are accepted.
    /// </summary>
    public static Byte[] Decode(String text)
    {
        String trimmed = text.TrimEnd('=');
        List<Byte> output = new(trimmed.Length * 5 / 8);
        Int32 buffer = 0;
        Int32 bitCount = 0;
        foreach (Char character in trimmed)
        {
            Int32 value = DecodeChar(character);
            if (value < 0)
            {
                throw new FormatException($"Invalid base32 character '{character}'.");
            }
            buffer = (buffer << 5) | value;
            bitCount += 5;
            if (bitCount < 8)
            {
                continue;
            }
            bitCount -= 8;
            output.Add((Byte)((buffer >> bitCount) & 0xFF));
        }
        return output.ToArray();
    }

    /// <summary>
    /// Method that checks whether the text is a valid base32 string of the expected decoded length.
    /// </summary>
    public static bool IsValid(String? text, Int32 byteLength)
    {
        if (text == null)
        {
            return false;
        }
        Int32 expectedLength = (byteLength * 8 + 4) / 5;
        if (text.Length != expectedLength)
        {
            return false;
        }
        foreach (Char character in text)
        {
            Int32 value = DecodeChar(character);
            if (value < 0)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Method that maps one base32 character to its 5-bit value, or -1 for an invalid character.
    /// </summary>
    private static Int32 DecodeChar(Char character)
    {
        if (character >= 'A' && character <= 'Z')
        {
            return character - 'A';
        }
        if (character >= 'a' && character <= 'z')
        {
            return character - 'a';
        }
        if (character >= '2' && character <= '7')
        {
            return character - '2' + 26;
        }
        return -1;
    }
}
