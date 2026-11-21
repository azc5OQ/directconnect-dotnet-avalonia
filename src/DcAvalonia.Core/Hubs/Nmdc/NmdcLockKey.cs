using System.Text;

namespace DcAvalonia.Core.Hubs.Nmdc;

/// <summary>
/// Class that computes the NMDC $Key answer for a $Lock challenge.
/// </summary>
public static class NmdcLockKey
{
    /// <summary>
    /// Lock that this client sends to peers. The EXTENDEDPROTOCOL prefix enables $Supports.
    /// </summary>
    public const String ClientLock = "EXTENDEDPROTOCOLABCABCABCABCABCABC";

    /// <summary>
    /// Method that extracts the lock bytes from a raw "$Lock lock Pk=..." line.
    /// </summary>
    public static Byte[] ExtractLock(Byte[] line)
    {
        Int32 start = "$Lock ".Length;
        if (line.Length <= start)
        {
            return [];
        }
        Int32 end = IndexOf(line, " Pk=", start);
        if (end < 0)
        {
            end = IndexOf(line, " ", start);
        }
        if (end < 0)
        {
            end = line.Length;
        }
        return line.AsSpan(start, end - start).ToArray();
    }

    /// <summary>
    /// Method that computes the escaped key bytes for a lock.
    /// </summary>
    public static Byte[] ComputeKey(Byte[] lockBytes)
    {
        Int32 length = lockBytes.Length;
        if (length < 3)
        {
            return [];
        }
        Byte[] key = new Byte[length];
        key[0] = (Byte)(lockBytes[0] ^ lockBytes[length - 1] ^ lockBytes[length - 2] ^ 5);
        for (Int32 index = 1; index < length; index++)
        {
            key[index] = (Byte)(lockBytes[index] ^ lockBytes[index - 1]);
        }
        for (Int32 index = 0; index < length; index++)
        {
            key[index] = (Byte)(((key[index] << 4) | (key[index] >> 4)) & 0xFF);
        }
        return Escape(key);
    }

    /// <summary>
    /// Method that checks whether a lock asks for the extended protocol.
    /// </summary>
    public static bool IsExtended(Byte[] lockBytes)
    {
        Byte[] prefix = Encoding.ASCII.GetBytes("EXTENDEDPROTOCOL");
        return lockBytes.AsSpan().StartsWith(prefix);
    }

    /// <summary>
    /// Method that replaces the bytes 0, 5, 36, 96, 124 and 126 with the /%DCNnnn%/ form.
    /// </summary>
    private static Byte[] Escape(Byte[] key)
    {
        List<Byte> output = new(key.Length + 16);
        foreach (Byte value in key)
        {
            bool mustEscape = value == 0 || value == 5 || value == 36 || value == 96 || value == 124 || value == 126;
            if (!mustEscape)
            {
                output.Add(value);
                continue;
            }
            Byte[] escaped = Encoding.ASCII.GetBytes($"/%DCN{value:000}%/");
            output.AddRange(escaped);
        }
        return output.ToArray();
    }

    /// <summary>
    /// Method that finds an ASCII pattern in a byte array from a start index.
    /// </summary>
    private static Int32 IndexOf(Byte[] data, String pattern, Int32 start)
    {
        Byte[] patternBytes = Encoding.ASCII.GetBytes(pattern);
        Int32 index = data.AsSpan(start).IndexOf(patternBytes);
        return index < 0 ? -1 : index + start;
    }
}
