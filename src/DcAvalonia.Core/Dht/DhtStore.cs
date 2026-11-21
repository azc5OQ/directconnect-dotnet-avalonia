using DcAvalonia.Core.Settings;

namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that saves the best known nodes in dht.json in the data folder and reads them at the next start, so the client can join the
/// DHT again without a bootstrap address. Saved nodes older than DhtOptions.SavedStateLifetime are not used.
/// </summary>
internal sealed class DhtStore
{
    /// <summary>
    /// Constructor that stores the path of dht.json.
    /// </summary>
    public DhtStore(String dataDirectory)
    {
        this._path = Path.Combine(dataDirectory, FileName);
    }

    /// <summary>
    /// Method that saves up to DhtOptions.MaxSavedNodes nodes, those that answered most recently first.
    /// </summary>
    public void Save(IEnumerable<DhtNode> nodes)
    {
        DhtSavedState state = new()
        {
            SavedAt = DateTime.UtcNow,
            Nodes = nodes
                .Where(node => node.Type < DhtOptions.RemovedNodeType)
                .OrderBy(node => node.Type)
                .ThenByDescending(node => node.LastSeen)
                .Take(DhtOptions.MaxSavedNodes)
                .Select(node => new DhtListEntry { Cid = node.Cid, Ip = node.Ip, UdpPort = node.UdpPort, })
                .ToList(),
        };
        JsonFile.Save(this._path, state);
    }

    /// <summary>
    /// Method that returns the saved nodes, or an empty list when there are none or they are too old.
    /// </summary>
    public List<DhtListEntry> Load()
    {
        if (!File.Exists(this._path))
        {
            return [];
        }
        DhtSavedState state = JsonFile.Load<DhtSavedState>(this._path);
        bool isRecent = DateTime.UtcNow - state.SavedAt < DhtOptions.SavedStateLifetime;
        return isRecent ? state.Nodes : [];
    }

    /// <summary>
    /// Name of the file in the data folder.
    /// </summary>
    public const String FileName = "dht.json";

    private readonly String _path;
}
