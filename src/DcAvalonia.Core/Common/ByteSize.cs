using System.Globalization;

namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that formats byte counts and transfer speeds for display.
/// </summary>
public static class ByteSize
{
    /// <summary>
    /// Method that formats a byte count with binary units, for example "1.25 GiB".
    /// </summary>
    public static String Format(Int64 bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }
        Double value = bytes;
        Int32 unitIndex = 0;
        while (value >= 1024 && unitIndex < _units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }
        return String.Format(CultureInfo.InvariantCulture, "{0:0.##} {1}", value, _units[unitIndex]);
    }

    /// <summary>
    /// Method that formats a speed in bytes per second, for example "2.1 MiB/s".
    /// </summary>
    public static String FormatSpeed(Double bytesPerSecond)
    {
        Int64 rounded = (Int64)Math.Round(bytesPerSecond);
        return $"{Format(rounded)}/s";
    }

    private static readonly String[] _units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];
}
