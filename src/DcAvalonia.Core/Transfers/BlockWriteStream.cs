using DcAvalonia.Core.Hashing;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that writes a run of blocks into the partial file of a download. When leaf hashes are known, each block is hashed while it is written
/// and compared with its leaf: a matching block is marked as downloaded, a different one stops the transfer with an InvalidDataException.
/// Without leaf hashes a block is marked as downloaded when all its bytes are written.
/// </summary>
internal sealed class BlockWriteStream : Stream
{
    /// <summary>
    /// Constructor that takes the open partial file and moves it to the first block of the run. The stream closes the file when it is disposed.
    /// </summary>
    public BlockWriteStream(FileStream file, BlockMap map, Byte[][]? leaves, Int32 firstBlock, Int32 blockCount)
    {
        this._file = file;
        this._map = map;
        this._leaves = leaves;
        this._block = firstBlock;
        this._endBlock = firstBlock + blockCount;
        this._file.Position = map.GetBlockStart(firstBlock);
    }

    /// <summary>
    /// Method that writes the next bytes of the run and finishes every block that becomes full.
    /// </summary>
    public override async ValueTask WriteAsync(ReadOnlyMemory<Byte> buffer, CancellationToken cancellationToken = default)
    {
        ReadOnlyMemory<Byte> rest = buffer;
        while (rest.Length > 0)
        {
            if (this._block >= this._endBlock)
            {
                throw new InvalidDataException("The other client sent more data than requested.");
            }
            Int64 blockLength = this._map.GetBlockLength(this._block);
            Int32 take = (Int32)Math.Min(blockLength - this._blockFilled, rest.Length);
            ReadOnlyMemory<Byte> part = rest.Slice(0, take);
            if (this._leaves != null)
            {
                this._hasher.Append(part.Span);
            }
            await this._file.WriteAsync(part, cancellationToken).ConfigureAwait(false);
            rest = rest.Slice(take);
            Int64 filled = this._blockFilled + take;
            if (filled < blockLength)
            {
                Interlocked.Exchange(ref this._blockFilled, filled);
                continue;
            }
            // The block is written to the file before it is marked as downloaded, since other users can download marked blocks
            // from the partial file (partial file sharing) and read the file, not the buffer of this stream.
            await this._file.FlushAsync(cancellationToken).ConfigureAwait(false);
            this.FinishBlock();
        }
    }

    /// <summary>
    /// Method that writes bytes from an array. It runs the asynchronous write and waits for it.
    /// </summary>
    public override void Write(Byte[] buffer, Int32 offset, Int32 count)
    {
        this.WriteAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    /// Method that writes buffered bytes to the file.
    /// </summary>
    public override void Flush()
    {
        this._file.Flush();
    }

    /// <summary>
    /// Method that writes buffered bytes to the file.
    /// </summary>
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return this._file.FlushAsync(cancellationToken);
    }

    /// <summary>
    /// Method that is not supported, since the stream only writes.
    /// </summary>
    public override Int32 Read(Byte[] buffer, Int32 offset, Int32 count)
    {
        throw new NotSupportedException();
    }

    /// <summary>
    /// Method that is not supported, since the blocks are written in order.
    /// </summary>
    public override Int64 Seek(Int64 offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <summary>
    /// Method that is not supported, since the file keeps its size.
    /// </summary>
    public override void SetLength(Int64 value)
    {
        throw new NotSupportedException();
    }

    /// <summary>
    /// Method that closes the partial file.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        await this._file.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that closes the partial file.
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._file.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>
    /// Method that checks the full block against its leaf hash, marks it as downloaded and moves to the next block.
    /// </summary>
    private void FinishBlock()
    {
        if (this._leaves != null)
        {
            Byte[] hash = this._hasher.Finish();
            bool matches = hash.AsSpan().SequenceEqual(this._leaves[this._block]);
            if (!matches)
            {
                this.FailedBlock = this._block;
                Interlocked.Exchange(ref this._blockFilled, 0);
                throw new InvalidDataException($"Block {this._block} does not match its TTH leaf.");
            }
        }
        this._map.MarkDone(this._block);
        this._block++;
        Interlocked.Exchange(ref this._blockFilled, 0);
    }

    /// <summary>
    /// Number of the block that failed its hash check, or -1 when none failed.
    /// </summary>
    public Int32 FailedBlock { get; private set; } = -1;

    /// <summary>
    /// Bytes written into the block that is not finished yet.
    /// </summary>
    public Int64 PendingBytes => Interlocked.Read(ref this._blockFilled);

    /// <summary>
    /// False, since the stream only writes.
    /// </summary>
    public override bool CanRead => false;

    /// <summary>
    /// False, since the blocks are written in order.
    /// </summary>
    public override bool CanSeek => false;

    /// <summary>
    /// True.
    /// </summary>
    public override bool CanWrite => true;

    /// <summary>
    /// Not supported.
    /// </summary>
    public override Int64 Length => throw new NotSupportedException();

    /// <summary>
    /// Not supported.
    /// </summary>
    public override Int64 Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    private readonly FileStream _file;
    private readonly BlockMap _map;
    private readonly Byte[][]? _leaves;
    private readonly TigerBlockHasher _hasher = new();
    private readonly Int32 _endBlock;
    private Int32 _block;
    private Int64 _blockFilled;
}
