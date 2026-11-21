using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that sums up the upload history of one user: address, client, how many files the user took and how much was sent.
/// </summary>
public sealed class UploadUserStatViewModel
{
    /// <summary>
    /// Constructor that sums up the entries of one user on one hub.
    /// </summary>
    public UploadUserStatViewModel(IReadOnlyList<UploadRecord> records)
    {
        UploadRecord newest = records
            .OrderByDescending(record => record.StartedAt)
            .First();
        this.Newest = newest;
        this.Nick = newest.Nick;
        this.HubName = newest.HubName;
        this.Ip = newest.Ip;
        this.Client = newest.Client;
        this.Requests = records.Count;
        this.FileCount = records
            .Where(record => record.Kind == UploadKind.File)
            .Select(record => record.FileName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        this.BytesSent = records.Sum(record => record.BytesSent);
        this.LastSeen = newest.StartedAt;
        this.AddressCount = records
            .Select(record => record.Ip)
            .Distinct(StringComparer.Ordinal)
            .Count();
    }

    /// <summary>
    /// Nick.
    /// </summary>
    public String Nick { get; }

    /// <summary>
    /// Newest request of the user, which names the hub, CID and address for blocking.
    /// </summary>
    public UploadRecord Newest { get; }

    /// <summary>
    /// Hub name.
    /// </summary>
    public String HubName { get; }

    /// <summary>
    /// Newest IP address.
    /// </summary>
    public String Ip { get; }

    /// <summary>
    /// Newest IP address, with the number of other addresses the user came from.
    /// </summary>
    public String IpText => this.AddressCount > 1 ? $"{this.Ip} (+{this.AddressCount - 1})" : this.Ip;

    /// <summary>
    /// Number of different IP addresses.
    /// </summary>
    public Int32 AddressCount { get; }

    /// <summary>
    /// Newest client name and version.
    /// </summary>
    public String Client { get; }

    /// <summary>
    /// Number of requests.
    /// </summary>
    public Int32 Requests { get; }

    /// <summary>
    /// Number of different files the user asked for.
    /// </summary>
    public Int32 FileCount { get; }

    /// <summary>
    /// Bytes sent to the user.
    /// </summary>
    public Int64 BytesSent { get; }

    /// <summary>
    /// Bytes sent for display.
    /// </summary>
    public String BytesSentText => ByteSize.Format(this.BytesSent);

    /// <summary>
    /// Time of the newest request, used for sorting.
    /// </summary>
    public DateTime LastSeen { get; }

    /// <summary>
    /// Time of the newest request for display.
    /// </summary>
    public String LastSeenText => UploadRecordRowViewModel.FormatTime(this.LastSeen);
}
