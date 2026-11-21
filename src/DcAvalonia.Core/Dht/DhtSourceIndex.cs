namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that keeps the sources other users published to this client (command PUB): which user has which file. A source is kept for
/// DhtOptions.SourceLifetime after its last publish. At most DhtOptions.MaxSourcesPerFile sources per file and
/// DhtOptions.MaxStoredFiles files are kept.
/// </summary>
public sealed class DhtSourceIndex
{
    /// <summary>
    /// Method that stores or renews a source.
    /// </summary>
    public void Add(String tth, DhtListEntry source)
    {
        DateTime now = DateTime.Now;
        lock (this._sync)
        {
            List<(DhtListEntry Source, DateTime AddedAt)>? sources = null;
            if (!this._files.TryGetValue(tth, out sources))
            {
                if (this._files.Count >= DhtOptions.MaxStoredFiles)
                {
                    return;
                }
                sources = [];
                this._files[tth] = sources;
            }
            sources.RemoveAll(entry => entry.Source.Cid == source.Cid);
            if (sources.Count >= DhtOptions.MaxSourcesPerFile)
            {
                sources.RemoveAt(0);
            }
            sources.Add((source, now));
        }
    }

    /// <summary>
    /// Method that returns the stored sources of a file that are not too old.
    /// </summary>
    public List<DhtListEntry> Find(String tth)
    {
        DateTime now = DateTime.Now;
        lock (this._sync)
        {
            List<(DhtListEntry Source, DateTime AddedAt)>? sources = null;
            if (!this._files.TryGetValue(tth, out sources))
            {
                return [];
            }
            return sources.Where(entry => now - entry.AddedAt < DhtOptions.SourceLifetime).Select(entry => entry.Source).ToList();
        }
    }

    /// <summary>
    /// Method that removes sources that are too old, and files without sources.
    /// </summary>
    public void RemoveOld()
    {
        DateTime now = DateTime.Now;
        lock (this._sync)
        {
            foreach (String tth in this._files.Keys.ToList())
            {
                List<(DhtListEntry Source, DateTime AddedAt)> sources = this._files[tth];
                sources.RemoveAll(entry => now - entry.AddedAt >= DhtOptions.SourceLifetime);
                if (sources.Count == 0)
                {
                    this._files.Remove(tth);
                }
            }
        }
    }

    /// <summary>
    /// Number of files with stored sources.
    /// </summary>
    public Int32 FileCount
    {
        get
        {
            lock (this._sync)
            {
                return this._files.Count;
            }
        }
    }

    private readonly Lock _sync = new();
    private readonly Dictionary<String, List<(DhtListEntry Source, DateTime AddedAt)>> _files = new(StringComparer.Ordinal);
}
