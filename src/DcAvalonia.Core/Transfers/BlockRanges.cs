using System.Globalization;
using System.Text;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that reads and writes the block ranges of a partial file as the PI field of the ADC command PSR (partial file sharing) carries them:
/// pairs of block numbers "start,end,start,end", where the end is the first block after the range. A block is the part of the file
/// that one Tiger tree leaf covers. Block numbers are 16-bit values, and one PSR carries at most 255 pairs.
/// </summary>
public static class BlockRanges
{
    /// <summary>
    /// Method that reads the PI field. It returns null when the field has an odd number of values, a value that is not a 16-bit number,
    /// a range whose end is not after its start, or more than MaxPairs pairs. An empty field gives an empty list.
    /// </summary>
    public static List<(Int32 Start, Int32 End)>? Parse(String text)
    {
        List<(Int32 Start, Int32 End)> ranges = [];
        if (text.Length == 0)
        {
            return ranges;
        }
        String[] values = text.Split(',');
        if (values.Length % 2 != 0 || values.Length / 2 > MaxPairs)
        {
            return null;
        }
        for (Int32 index = 0; index < values.Length; index += 2)
        {
            UInt16 start = 0;
            UInt16 end = 0;
            bool status = UInt16.TryParse(values[index], NumberStyles.None, CultureInfo.InvariantCulture, out start)
                && UInt16.TryParse(values[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out end);
            if (!status || end <= start)
            {
                return null;
            }
            ranges.Add((start, end));
        }
        return ranges;
    }

    /// <summary>
    /// Method that writes the ranges as the PI field.
    /// </summary>
    public static String Format(IReadOnlyList<(Int32 Start, Int32 End)> ranges)
    {
        StringBuilder text = new();
        foreach ((Int32 Start, Int32 End) range in ranges)
        {
            if (text.Length > 0)
            {
                text.Append(',');
            }
            text.Append(range.Start.ToString(CultureInfo.InvariantCulture)).Append(',').Append(range.End.ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    /// <summary>
    /// Method that returns the downloaded blocks of a map as ranges. When there are more than MaxPairs runs of blocks,
    /// only the first MaxPairs are returned. Block numbers above the 16-bit limit are left out.
    /// </summary>
    public static List<(Int32 Start, Int32 End)> FromMap(BlockMap map)
    {
        List<(Int32 Start, Int32 End)> ranges = [];
        Int32 count = Math.Min(map.BlockCount, UInt16.MaxValue);
        Int32 index = 0;
        while (index < count && ranges.Count < MaxPairs)
        {
            if (!map.IsDone(index))
            {
                index++;
                continue;
            }
            Int32 start = index;
            while (index < count && map.IsDone(index))
            {
                index++;
            }
            ranges.Add((start, index));
        }
        return ranges;
    }

    /// <summary>
    /// Method that tells whether a block lies inside one of the ranges.
    /// </summary>
    public static bool Contains(IReadOnlyList<(Int32 Start, Int32 End)> ranges, Int32 block)
    {
        foreach ((Int32 Start, Int32 End) range in ranges)
        {
            if (block >= range.Start && block < range.End)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Largest number of pairs in one PSR command. The ADC extension allows 510 values.
    /// </summary>
    public const Int32 MaxPairs = 255;
}
