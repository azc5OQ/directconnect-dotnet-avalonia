using System.Net;
using System.Security.Cryptography;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Net;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that moves file data over a peer connection and reports the progress to the transfer tracker.
/// The NMDC and ADC sessions share it, since only the command lines differ between the protocols.
/// </summary>
internal static class PeerTransferHelper
{
    /// <summary>
    /// Method that receives the byteCount bytes the other client announced for a request and writes them where the request belongs:
    /// leaf hashes into memory, a file list into its partial file, blocks into the partial file of the download with a check of each block.
    /// isCompressed tells that the bytes arrive as a zlib stream.
    /// </summary>
    public static async Task ReceiveAsync(LineConnection connection, DownloadRequest request, Int64 byteCount, bool isCompressed, ConnectionManager manager, IHub hub, HubUser user, CancellationToken cancellationToken)
    {
        QueueItem item = request.Item;
        DownloadManager downloads = manager.Downloads;
        TransferTracker tracker = manager.Transfers;
        bool isLeaves = request.Kind == DownloadRequestKind.TreeLeaves;
        if (isLeaves && byteCount > DownloadManager.MaxLeafBytes)
        {
            throw new InvalidDataException("The leaf list of the other client is too large.");
        }
        if (request.Kind == DownloadRequestKind.FileBlocks && byteCount != request.Length)
        {
            throw new InvalidDataException("The other client announced a different number of bytes than requested.");
        }
        Transfer transfer = new()
        {
            Direction = TransferDirection.Download,
            Nick = user.Nick,
            HubName = hub.Name,
            HubAddress = hub.Address,
            Cid = user.Cid,
            Ip = AccessList.FormatAddress(GetAddress(connection)),
            IsEncrypted = connection.IsSecure,
            FileName = item.FileName,
            Size = byteCount,
            StartOffset = request.StartOffset,
            FileSize = item.IsFileList ? byteCount : item.Size,
        };

        // Leaf hashes are a few kilobytes that every file download starts with, so they are not shown as a transfer.
        if (!isLeaves)
        {
            tracker.Add(transfer);
        }
        bool isReceiving = downloads.AddReceiver(item, connection);
        if (!isReceiving)
        {
            if (!isLeaves)
            {
                tracker.Remove(transfer);
            }
            throw new IOException("The download was removed from the queue.");
        }
        Stream destination;
        try
        {
            destination = downloads.OpenDestination(request);
        }
        catch
        {
            downloads.RemoveReceiver(item, connection);
            if (!isLeaves)
            {
                tracker.Remove(transfer);
            }
            throw;
        }
        try
        {
            void OnProgress(Int64 count)
            {
                // A removed item stops at the next piece of data, so its partial file is closed and can be wiped.
                if (item.IsRemoved)
                {
                    throw new IOException("The download was removed from the queue.");
                }
                transfer.AddBytes(count);
                downloads.ReportProgress(request, count);
            }
            if (isCompressed)
            {
                await connection.CopyInflatedBytesAsync(destination, byteCount, OnProgress, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await connection.CopyBytesAsync(destination, byteCount, OnProgress, cancellationToken).ConfigureAwait(false);
            }
            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException) when (destination is BlockWriteStream { FailedBlock: >= 0 })
        {
            request.HasFailedBlock = true;
            throw;
        }
        finally
        {
            downloads.RemoveReceiver(item, connection);
            downloads.CloseDestination(request, destination);
            await destination.DisposeAsync().ConfigureAwait(false);
            if (!isLeaves)
            {
                tracker.Remove(transfer);
            }
        }
    }

    /// <summary>
    /// Method that sends the bytes of an opened upload, as a zlib stream when compress is set, and records the upload in the upload history,
    /// also when the connection fails.
    /// </summary>
    public static async Task SendAsync(LineConnection connection, UploadSource source, bool compress, TransferTracker tracker, UploadManager uploads, IHub hub, HubUser user, String identifier, CancellationToken cancellationToken)
    {
        IPAddress? address = GetAddress(connection);
        Transfer transfer = new()
        {
            Direction = TransferDirection.Upload,
            Nick = user.Nick,
            HubName = hub.Name,
            HubAddress = hub.Address,
            Cid = user.Cid,
            Ip = AccessList.FormatAddress(address),
            IsEncrypted = connection.IsSecure,
            Identifier = identifier,
            FileName = source.Name,
            Size = source.Length,
            StartOffset = source.StartOffset,
            FileSize = source.TotalSize,
        };
        // Stopping cancels the pending socket write, so a stalled upload ends at once too. The session then closes the connection.
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        transfer.SetStopAction(stop.Cancel);
        tracker.Add(transfer);
        try
        {
            if (compress)
            {
                await connection.SendCompressedStreamAsync(source.Stream, source.Length, transfer.AddBytes, stop.Token).ConfigureAwait(false);
            }
            else
            {
                await connection.SendStreamAsync(source.Stream, source.Length, transfer.AddBytes, stop.Token).ConfigureAwait(false);
            }
        }
        finally
        {
            transfer.SetStopAction(null);
            tracker.Remove(transfer);
            uploads.RecordUpload(hub, user, address, identifier, source, transfer.StartedAt, transfer.Transferred, transfer.StopReason);
        }
    }

    /// <summary>
    /// Method that returns the text stored with a download whose request ended with an exception.
    /// A wrong block and wrong data keep their own message, everything else is a broken connection.
    /// </summary>
    public static String DescribeFailure(Exception exception)
    {
        return exception is InvalidDataException ? exception.Message : "The transfer was interrupted.";
    }

    /// <summary>
    /// Method that returns the IP address of the other side of a peer connection, or null when the socket is closed.
    /// </summary>
    public static IPAddress? GetAddress(LineConnection connection)
    {
        try
        {
            return connection.RemoteEndPoint?.Address;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Method that stores the address of the other side of a peer connection in the user list of the hub.
    /// </summary>
    public static void StoreUserAddress(LineConnection connection, IHub hub, HubUser user)
    {
        IPAddress? address = GetAddress(connection);
        if (address != null)
        {
            hub.SetUserAddress(user, address);
        }
    }

    /// <summary>
    /// Method that creates a random token for ADC connection requests.
    /// </summary>
    public static String CreateToken()
    {
        Byte[] bytes = RandomNumberGenerator.GetBytes(8);
        return Base32.Encode(bytes);
    }
}
