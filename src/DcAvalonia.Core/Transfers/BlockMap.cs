using System.Globalization;
using System.Text;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that records which blocks of a queued file are downloaded and which are being downloaded now.
/// A block is the part of the file that one Tiger tree leaf covers, so each block can be checked on its own
/// and different blocks can come from different users at the same time.
/// </summary>
public sealed class BlockMap
{
    /// <summary>
    /// Constructor that creates a map with no downloaded blocks.
    /// </summary>
    public BlockMap(Int64 fileSize, Int64 blockSize)
    {
        this.FileSize = fileSize;
        this.BlockSize = blockSize;
        this.BlockCount = (Int32)((fileSize + blockSize - 1) / blockSize);
        this._done = new bool[this.BlockCount];
        this._taken = new bool[this.BlockCount];
    }

    /// <summary>
    /// Method that returns the offset of the first byte of a block.
    /// </summary>
    public Int64 GetBlockStart(Int32 index)
    {
        return index * this.BlockSize;
    }

    /// <summary>
    /// Method that returns the number of bytes in a block. Only the last block can be shorter than the block size.
    /// </summary>
    public Int64 GetBlockLength(Int32 index)
    {
        return Math.Min(this.BlockSize, this.FileSize - this.GetBlockStart(index));
    }

    /// <summary>
    /// Method that reserves the first run of blocks that are neither downloaded nor reserved, at most maxBlocks long.
    /// It returns false when no such block is left.
    /// </summary>
    public bool TryTake(Int32 maxBlocks, out Int32 firstBlock, out Int32 blockCount)
    {
        return this.TryTake(maxBlocks, null, out firstBlock, out blockCount);
    }

    /// <summary>
    /// Method that reserves the first run of blocks that are neither downloaded nor reserved and that the source has, at most maxBlocks long.
    /// isAvailable tells whether the source has a block; null means it has every block. It returns false when no such block is left.
    /// </summary>
    public bool TryTake(Int32 maxBlocks, Func<Int32, bool>? isAvailable, out Int32 firstBlock, out Int32 blockCount)
    {
        lock (this._sync)
        {
            firstBlock = 0;
            blockCount = 0;
            Int32 index = 0;
            while (index < this.BlockCount && !this.IsFree(index, isAvailable))
            {
                index++;
            }
            if (index == this.BlockCount)
            {
                return false;
            }
            firstBlock = index;
            while (index < this.BlockCount && blockCount < maxBlocks && this.IsFree(index, isAvailable))
            {
                this._taken[index] = true;
                blockCount++;
                index++;
            }
            return true;
        }
    }

    /// <summary>
    /// Method that tells whether a block is left that is neither downloaded nor reserved and that the source has.
    /// isAvailable tells whether the source has a block; null means it has every block.
    /// </summary>
    public bool HasFreeBlock(Func<Int32, bool>? isAvailable)
    {
        lock (this._sync)
        {
            for (Int32 index = 0; index < this.BlockCount; index++)
            {
                if (this.IsFree(index, isAvailable))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Method that ends the reservation of a run of blocks. Blocks that were downloaded stay downloaded.
    /// </summary>
    public void Release(Int32 firstBlock, Int32 blockCount)
    {
        lock (this._sync)
        {
            for (Int32 index = firstBlock; index < firstBlock + blockCount && index < this.BlockCount; index++)
            {
                this._taken[index] = false;
            }
        }
    }

    /// <summary>
    /// Method that marks a block as downloaded.
    /// </summary>
    public void MarkDone(Int32 index)
    {
        lock (this._sync)
        {
            if (this._done[index])
            {
                return;
            }
            this._done[index] = true;
            this._doneBytes += this.GetBlockLength(index);
        }
    }

    /// <summary>
    /// Method that marks a block as missing again, for example after it failed its hash check.
    /// </summary>
    public void ClearDone(Int32 index)
    {
        lock (this._sync)
        {
            if (!this._done[index])
            {
                return;
            }
            this._done[index] = false;
            this._doneBytes -= this.GetBlockLength(index);
        }
    }

    /// <summary>
    /// Method that tells whether a block is downloaded.
    /// </summary>
    public bool IsDone(Int32 index)
    {
        lock (this._sync)
        {
            return this._done[index];
        }
    }

    /// <summary>
    /// Method that writes the downloaded blocks as ranges of block numbers, for example "0-11,14,20-31". No downloaded block gives an empty text.
    /// </summary>
    public String FormatDone()
    {
        StringBuilder text = new();
        lock (this._sync)
        {
            Int32 index = 0;
            while (index < this.BlockCount)
            {
                if (!this._done[index])
                {
                    index++;
                    continue;
                }
                Int32 first = index;
                while (index + 1 < this.BlockCount && this._done[index + 1])
                {
                    index++;
                }
                if (text.Length > 0)
                {
                    text.Append(',');
                }
                text.Append(first.ToString(CultureInfo.InvariantCulture));
                if (index > first)
                {
                    text.Append('-').Append(index.ToString(CultureInfo.InvariantCulture));
                }
                index++;
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// Method that marks the blocks named in a text written by FormatDone as downloaded. Parts that are not valid ranges are skipped.
    /// </summary>
    public void ParseDone(String text)
    {
        foreach (String part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            String[] ends = part.Split('-');
            Int32 first = 0;
            Int32 last = 0;
            bool status = Int32.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out first);
            if (!status)
            {
                continue;
            }
            last = first;
            if (ends.Length > 1)
            {
                status = Int32.TryParse(ends[1], NumberStyles.None, CultureInfo.InvariantCulture, out last);
                if (!status)
                {
                    continue;
                }
            }
            for (Int32 index = first; index <= last && index < this.BlockCount; index++)
            {
                this.MarkDone(index);
            }
        }
    }

    /// <summary>
    /// Method that tells whether a block is neither downloaded nor reserved and the source has it. The caller holds the lock.
    /// </summary>
    private bool IsFree(Int32 index, Func<Int32, bool>? isAvailable)
    {
        return !this._done[index] && !this._taken[index] && (isAvailable == null || isAvailable(index));
    }

    /// <summary>
    /// Size of the file in bytes.
    /// </summary>
    public Int64 FileSize { get; }

    /// <summary>
    /// Size of one block in bytes.
    /// </summary>
    public Int64 BlockSize { get; }

    /// <summary>
    /// Number of blocks in the file.
    /// </summary>
    public Int32 BlockCount { get; }

    /// <summary>
    /// Whether every block is downloaded.
    /// </summary>
    public bool IsComplete
    {
        get
        {
            lock (this._sync)
            {
                return this._doneBytes == this.FileSize;
            }
        }
    }

    /// <summary>
    /// Whether a block is left that is neither downloaded nor reserved.
    /// </summary>
    public bool HasFreeBlocks
    {
        get
        {
            lock (this._sync)
            {
                for (Int32 index = 0; index < this.BlockCount; index++)
                {
                    if (!this._done[index] && !this._taken[index])
                    {
                        return true;
                    }
                }
                return false;
            }
        }
    }

    /// <summary>
    /// Number of bytes in downloaded blocks.
    /// </summary>
    public Int64 DoneBytes
    {
        get
        {
            lock (this._sync)
            {
                return this._doneBytes;
            }
        }
    }

    private readonly Lock _sync = new();
    private readonly bool[] _done;
    private readonly bool[] _taken;
    private Int64 _doneBytes;
}
