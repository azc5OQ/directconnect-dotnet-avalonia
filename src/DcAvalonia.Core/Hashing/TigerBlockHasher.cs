using Org.BouncyCastle.Crypto.Digests;

namespace DcAvalonia.Core.Hashing;

/// <summary>
/// Class that computes the Tiger tree hash of one block of a file from data that arrives in pieces.
/// A block is the part of a file that one stored leaf covers. Its hash is the root of the tree over the 1024-byte segments of the block,
/// which is the value another client sends for this block in its leaf list.
/// </summary>
public sealed class TigerBlockHasher
{
    /// <summary>
    /// Method that adds the next bytes of the block.
    /// </summary>
    public void Append(ReadOnlySpan<Byte> data)
    {
        ReadOnlySpan<Byte> rest = data;
        while (rest.Length > 0)
        {
            Int32 take = Math.Min(TigerTree.LeafSize - this._filled, rest.Length);
            rest.Slice(0, take).CopyTo(this._segment.AsSpan(this._filled));
            this._filled += take;
            rest = rest.Slice(take);
            if (this._filled == TigerTree.LeafSize)
            {
                this.PushSegment();
            }
        }
    }

    /// <summary>
    /// Method that returns the hash of the bytes added so far and prepares the hasher for the next block.
    /// </summary>
    public Byte[] Finish()
    {
        // A partial segment at the end is hashed as it is. A block without any bytes is hashed as one empty segment.
        if (this._filled > 0 || this._stack.Count == 0)
        {
            this.PushSegment();
        }
        return TigerTree.FoldStack(this._digest, this._stack);
    }

    /// <summary>
    /// Method that hashes the collected segment and adds it to the tree.
    /// </summary>
    private void PushSegment()
    {
        Byte[] leaf = TigerTree.HashLeaf(this._digest, this._segment.AsSpan(0, this._filled));
        TigerTree.PushNode(this._digest, this._stack, leaf);
        this._filled = 0;
    }

    private readonly TigerDigest _digest = new();
    private readonly Stack<(Int32 Level, Byte[] Hash)> _stack = new();
    private readonly Byte[] _segment = new Byte[TigerTree.LeafSize];
    private Int32 _filled;
}
