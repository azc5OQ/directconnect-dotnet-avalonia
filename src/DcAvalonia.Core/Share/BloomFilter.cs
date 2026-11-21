namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that builds the bloom filter of the ADC extension BLOM. A bloom filter is a bit array that answers the question
/// "can this hash be in the set" without storing the hashes: every hash sets a fixed number of bits, and a hash whose bits
/// are not all set is not in the set. The hub uses it to pass a search for a file hash on only to the clients that can have the file.
/// </summary>
public static class BloomFilter
{
    /// <summary>
    /// Largest filter the client builds, in bytes.
    /// </summary>
    public const Int32 MaxByteCount = 8 * 1024 * 1024;

    private const Int32 HashBits = 192;

    /// <summary>
    /// Method that checks the values a hub asks for: the size in bytes, the number of bit positions per hash
    /// and the number of hash bits each position is made of. All positions together cannot use more than the 192 bits of a TTH root.
    /// </summary>
    public static bool AreValidParameters(Int64 byteCount, Int32 hashCount, Int32 bitsPerHash)
    {
        bool isSizeValid = byteCount > 0 && byteCount <= MaxByteCount;
        bool areBitsValid = hashCount > 0 && bitsPerHash > 0 && bitsPerHash <= 64 && (Int64)hashCount * bitsPerHash <= HashBits;
        return isSizeValid && areBitsValid;
    }

    /// <summary>
    /// Method that builds the filter over TTH roots of 24 bytes each. Bit number n of the filter is bit n modulo 8 of byte n divided by 8.
    /// </summary>
    public static Byte[] Build(IEnumerable<Byte[]> hashes, Int32 byteCount, Int32 hashCount, Int32 bitsPerHash)
    {
        Byte[] filter = new Byte[byteCount];
        Int64 bitCount = (Int64)byteCount * 8;
        foreach (Byte[] hash in hashes)
        {
            if (hash.Length * 8 < HashBits)
            {
                continue;
            }
            for (Int32 number = 0; number < hashCount; number++)
            {
                Int64 position = GetPosition(hash, number, bitsPerHash, bitCount);
                filter[position / 8] |= (Byte)(1 << (Int32)(position % 8));
            }
        }
        return filter;
    }

    /// <summary>
    /// Method that checks whether all bits of a hash are set in a filter. False means that the hash was not added.
    /// True means that it was added, or that other hashes set the same bits.
    /// </summary>
    public static bool MayContain(Byte[] filter, Byte[] hash, Int32 hashCount, Int32 bitsPerHash)
    {
        Int64 bitCount = (Int64)filter.Length * 8;
        for (Int32 number = 0; number < hashCount; number++)
        {
            Int64 position = GetPosition(hash, number, bitsPerHash, bitCount);
            bool isSet = (filter[position / 8] & (1 << (Int32)(position % 8))) != 0;
            if (!isSet)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Method that returns one bit position for a hash. The hash is read as a row of bits that starts at the lowest bit
    /// of the first byte. Position number n is the number made of bitsPerHash bits that start at bit n times bitsPerHash,
    /// modulo the number of bits in the filter.
    /// </summary>
    private static Int64 GetPosition(Byte[] hash, Int32 number, Int32 bitsPerHash, Int64 bitCount)
    {
        UInt64 value = 0;
        Int32 start = number * bitsPerHash;
        for (Int32 index = 0; index < bitsPerHash; index++)
        {
            Int32 bit = start + index;
            bool isSet = (hash[bit / 8] & (1 << (bit % 8))) != 0;
            if (isSet)
            {
                value |= 1UL << index;
            }
        }
        return (Int64)(value % (UInt64)bitCount);
    }
}
