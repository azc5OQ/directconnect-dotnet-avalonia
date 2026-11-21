using Org.BouncyCastle.Crypto.Digests;

namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that computes Tiger hashes with the BouncyCastle implementation.
/// </summary>
public static class TigerHash
{
    /// <summary>
    /// Size of a Tiger hash in bytes.
    /// </summary>
    public const Int32 HashSize = 24;

    /// <summary>
    /// Method that computes the 24-byte Tiger hash of the data.
    /// </summary>
    public static Byte[] Compute(ReadOnlySpan<Byte> data)
    {
        TigerDigest digest = new();
        digest.BlockUpdate(data);
        Byte[] result = new Byte[TigerHash.HashSize];
        digest.DoFinal(result, 0);
        return result;
    }
}
