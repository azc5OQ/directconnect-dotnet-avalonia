using DcAvalonia.Core.Common;

namespace DcAvalonia.Core.Hashing;

/// <summary>
/// Class that holds a computed Tiger tree: the root and the hashes of each block.
/// </summary>
public class TigerTreeResult
{
    /// <summary>
    /// Constructor that stores the root, the block size and the block hashes.
    /// </summary>
    public TigerTreeResult(Byte[] root, Int64 blockSize, List<Byte[]> leaves)
    {
        this.Root = root;
        this.BlockSize = blockSize;
        this.Leaves = leaves;
    }

    /// <summary>
    /// Method that joins the block hashes into one byte array, the format TTHL transfers use.
    /// </summary>
    public Byte[] GetLeafBytes()
    {
        Byte[] result = new Byte[this.Leaves.Count * TigerHash.HashSize];
        for (Int32 index = 0; index < this.Leaves.Count; index++)
        {
            Buffer.BlockCopy(this.Leaves[index], 0, result, index * TigerHash.HashSize, TigerHash.HashSize);
        }
        return result;
    }

    /// <summary>
    /// Root hash in base32, the value shown as TTH.
    /// </summary>
    public String RootBase32 => Base32.Encode(this.Root);

    /// <summary>
    /// Root hash bytes.
    /// </summary>
    public Byte[] Root { get; }

    /// <summary>
    /// Size of the data covered by one stored leaf.
    /// </summary>
    public Int64 BlockSize { get; }

    /// <summary>
    /// Hashes of each block in file order.
    /// </summary>
    public List<Byte[]> Leaves { get; }
}
