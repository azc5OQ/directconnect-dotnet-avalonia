using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that creates access list entries from the places a user shows up: the user list, a transfer, the upload history and a refused request.
/// </summary>
public static class AccessEntries
{
    /// <summary>
    /// Method that creates an entry for a user in the user list of a hub.
    /// </summary>
    public static AccessEntry FromHubUser(IHub hub, HubUser user)
    {
        return new AccessEntry
        {
            Nick = user.Nick,
            HubName = hub.Name,
            HubAddress = hub.Address,
            Cid = user.Cid,
            Ip = user.Ip,
        };
    }

    /// <summary>
    /// Method that creates an entry for the other user of a running upload.
    /// </summary>
    public static AccessEntry FromTransfer(Transfer transfer)
    {
        return new AccessEntry
        {
            Nick = transfer.Nick,
            HubName = transfer.HubName,
            HubAddress = transfer.HubAddress,
            Cid = transfer.Cid,
            Ip = transfer.Ip,
        };
    }

    /// <summary>
    /// Method that creates an entry for the user of an upload history entry.
    /// </summary>
    public static AccessEntry FromRecord(UploadRecord record)
    {
        return new AccessEntry
        {
            Nick = record.Nick,
            HubName = record.HubName,
            HubAddress = record.HubAddress,
            Cid = record.Cid,
            Ip = record.Ip,
        };
    }

    /// <summary>
    /// Method that creates an entry for the user of a refused request.
    /// </summary>
    public static AccessEntry FromRefusal(RefusedRequest request)
    {
        return new AccessEntry
        {
            Nick = request.Nick,
            HubName = request.HubName,
            HubAddress = request.HubAddress,
            Cid = request.Cid,
            Ip = request.Ip,
        };
    }
}
