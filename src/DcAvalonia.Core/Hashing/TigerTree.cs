using DcAvalonia.Core.Common;
using Org.BouncyCastle.Crypto.Digests;

namespace DcAvalonia.Core.Hashing;

/// <summary>
/// Class that computes Tiger tree hashes (TTH) as defined by the THEX format used on the DC network.
/// </summary>
public static class TigerTree
{
    /// <summary>
    /// Size of one leaf segment in bytes.
    /// </summary>
    public const Int32 LeafSize = 1024;

    /// <summary>
    /// Smallest block size stored for TTHL, the same value DC++ uses.
    /// </summary>
    public const Int64 MinimumBlockSize = 64 * 1024;

    private const Int32 ReadBufferSize = 1024 * 1024;

    /// <summary>
    /// Method that picks the block size for stored leaves, so a file has at most 512 blocks.
    /// </summary>
    public static Int64 CalculateBlockSize(Int64 fileSize)
    {
        Int64 blockSize = LeafSize;
        Int64 maxHashes = 512;
        while (maxHashes * blockSize < fileSize)
        {
            blockSize *= 2;
        }
        return Math.Max(blockSize, MinimumBlockSize);
    }

    /// <summary>
    /// Method that returns the block size of a leaf list received from another client: the smallest size, starting at 1024 bytes
    /// and doubling, at which the given number of leaves covers the file. Clients choose their own block size, so it is derived from the list.
    /// </summary>
    public static Int64 GetBlockSizeForLeaves(Int64 fileSize, Int32 leafCount)
    {
        Int64 blockSize = LeafSize;
        while (blockSize * leafCount < fileSize)
        {
            blockSize *= 2;
        }
        return blockSize;
    }

    /// <summary>
    /// Method that hashes a whole stream and returns the root and the block level leaves.
    /// The stream is read in batches and the 64 KiB pieces of a batch are hashed on several processor cores at the same time.
    /// This is possible because a Tiger tree hashes each piece on its own and only combines the results:
    /// the hash of a block is the root of the tree over the hashes of its pieces.
    /// </summary>
    public static TigerTreeResult Compute(Stream stream, Int64 fileSize, Action<Int64>? progress, CancellationToken cancellationToken)
    {
        Int64 blockSize = CalculateBlockSize(fileSize);
        Int32 pieceSize = (Int32)MinimumBlockSize;
        Int32 piecesPerBlock = (Int32)(blockSize / pieceSize);
        List<Byte[]> blockHashes = [];
        List<Byte[]> blockPieces = new(piecesPerBlock);
        Byte[] buffer = new Byte[ReadBufferSize];
        Byte[][] pieceHashes = new Byte[ReadBufferSize / pieceSize][];
        ParallelOptions options = new()
        {
            // One core stays free, so the window stays responsive while a large share is hashed.
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1),
            CancellationToken = cancellationToken,
        };
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Int32 filled = stream.ReadAtLeast(buffer, buffer.Length, false);
            if (filled == 0)
            {
                break;
            }
            Int32 pieceCount = (filled + pieceSize - 1) / pieceSize;
            Parallel.For(0, pieceCount, options, () => new TigerBlockHasher(), (index, state, hasher) =>
            {
                Int32 offset = index * pieceSize;
                hasher.Append(buffer.AsSpan(offset, Math.Min(pieceSize, filled - offset)));
                pieceHashes[index] = hasher.Finish();
                return hasher;
            }, hasher => { });
            for (Int32 index = 0; index < pieceCount; index++)
            {
                blockPieces.Add(pieceHashes[index]);
                if (blockPieces.Count == piecesPerBlock)
                {
                    blockHashes.Add(ComputeRoot(blockPieces));
                    blockPieces.Clear();
                }
            }
            progress?.Invoke(filled);

            // Only the last batch of a stream is shorter than the buffer.
            if (filled < buffer.Length)
            {
                break;
            }
        }
        if (blockPieces.Count > 0)
        {
            blockHashes.Add(ComputeRoot(blockPieces));
        }
        if (blockHashes.Count == 0)
        {
            // An empty file has a single leaf hashed from zero bytes.
            blockHashes.Add(HashLeaf(new TigerDigest(), ReadOnlySpan<Byte>.Empty));
        }
        Byte[] root = ComputeRoot(blockHashes);
        return new TigerTreeResult(root, blockSize, blockHashes);
    }

    /// <summary>
    /// Method that reduces a list of hashes on one tree level to the root, promoting an odd last node unchanged.
    /// </summary>
    public static Byte[] ComputeRoot(IReadOnlyList<Byte[]> hashes)
    {
        TigerDigest digest = new();
        List<Byte[]> level = [.. hashes];
        while (level.Count > 1)
        {
            List<Byte[]> next = new((level.Count + 1) / 2);
            for (Int32 index = 0; index < level.Count; index += 2)
            {
                if (index + 1 >= level.Count)
                {
                    next.Add(level[index]);
                    continue;
                }
                next.Add(HashInternal(digest, level[index], level[index + 1]));
            }
            level = next;
        }
        return level[0];
    }

    /// <summary>
    /// Method that hashes one leaf segment with the 0x00 prefix.
    /// </summary>
    public static Byte[] HashLeaf(TigerDigest digest, ReadOnlySpan<Byte> data)
    {
        digest.Update(0x00);
        digest.BlockUpdate(data);
        Byte[] result = new Byte[TigerHash.HashSize];
        digest.DoFinal(result, 0);
        return result;
    }

    /// <summary>
    /// Method that hashes two child nodes with the 0x01 prefix.
    /// </summary>
    public static Byte[] HashInternal(TigerDigest digest, Byte[] left, Byte[] right)
    {
        digest.Update(0x01);
        digest.BlockUpdate(left, 0, left.Length);
        digest.BlockUpdate(right, 0, right.Length);
        Byte[] result = new Byte[TigerHash.HashSize];
        digest.DoFinal(result, 0);
        return result;
    }

    /// <summary>
    /// Method that adds a leaf to the stack and merges nodes of equal level, like a binary counter.
    /// </summary>
    internal static void PushNode(TigerDigest digest, Stack<(Int32 Level, Byte[] Hash)> stack, Byte[] leaf)
    {
        Int32 level = 0;
        Byte[] hash = leaf;
        while (stack.Count > 0 && stack.Peek().Level == level)
        {
            (Int32 Level, Byte[] Hash) left = stack.Pop();
            hash = HashInternal(digest, left.Hash, hash);
            level++;
        }
        stack.Push((level, hash));
    }

    /// <summary>
    /// Method that combines the nodes left on the stack from the right side, which gives the THEX result for an incomplete subtree.
    /// </summary>
    internal static Byte[] FoldStack(TigerDigest digest, Stack<(Int32 Level, Byte[] Hash)> stack)
    {
        Byte[] hash = stack.Pop().Hash;
        while (stack.Count > 0)
        {
            Byte[] left = stack.Pop().Hash;
            hash = HashInternal(digest, left, hash);
        }
        return hash;
    }
}
