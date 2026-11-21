namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that keeps the known nodes of the DHT, sorted by their distance to the own client ID. The distance of two IDs is their bytes
/// combined with exclusive or (XOR), read as a 192-bit number. Nodes are grouped by the position of the highest bit of that distance,
/// and each group holds at most DhtOptions.BucketSize nodes, so the client knows many nodes close to its own ID and a few far away.
/// </summary>
public sealed class DhtRoutingTable
{
    /// <summary>
    /// Constructor that stores the own client ID.
    /// </summary>
    public DhtRoutingTable(Byte[] ownCid)
    {
        this._ownCid = ownCid;
        for (Int32 index = 0; index < this._buckets.Length; index++)
        {
            this._buckets[index] = [];
        }
    }

    /// <summary>
    /// Method that returns the group of a client ID: the position of the highest bit in which it differs from the own ID,
    /// 191 for the highest bit of the first byte. It returns -1 for the own ID.
    /// </summary>
    public static Int32 GetBucketIndex(Byte[] ownCid, Byte[] cid)
    {
        for (Int32 index = 0; index < ownCid.Length; index++)
        {
            Int32 difference = ownCid[index] ^ cid[index];
            if (difference == 0)
            {
                continue;
            }
            Int32 highestBit = 7;
            while ((difference & (1 << highestBit)) == 0)
            {
                highestBit--;
            }
            return ((ownCid.Length - 1 - index) * 8) + highestBit;
        }
        return -1;
    }

    /// <summary>
    /// Method that compares the distances of two IDs to a target. It returns a negative number when the first is closer.
    /// </summary>
    public static Int32 CompareDistance(Byte[] target, Byte[] first, Byte[] second)
    {
        for (Int32 index = 0; index < target.Length; index++)
        {
            Int32 firstDistance = target[index] ^ first[index];
            Int32 secondDistance = target[index] ^ second[index];
            if (firstDistance != secondDistance)
            {
                return firstDistance - secondDistance;
            }
        }
        return 0;
    }

    /// <summary>
    /// Method that returns the node with the client ID, or null.
    /// </summary>
    public DhtNode? Find(String cid)
    {
        lock (this._sync)
        {
            DhtNode? node = null;
            this._byCid.TryGetValue(cid, out node);
            return node;
        }
    }

    /// <summary>
    /// Method that adds a node, or returns the node already stored with that client ID. When the group of the node is full,
    /// the node of that group with the highest type replaces it if that type is at least 3, so nodes that answered stay.
    /// It returns null when the node was not stored: the own ID, or a full group of nodes that answered.
    /// </summary>
    public DhtNode? Add(DhtNode node)
    {
        Int32 bucketIndex = GetBucketIndex(this._ownCid, node.CidBytes);
        if (bucketIndex < 0)
        {
            return null;
        }
        lock (this._sync)
        {
            DhtNode? existing = null;
            if (this._byCid.TryGetValue(node.Cid, out existing))
            {
                return existing;
            }
            List<DhtNode> bucket = this._buckets[bucketIndex];
            if (bucket.Count >= DhtOptions.BucketSize)
            {
                DhtNode? worst = bucket.OrderByDescending(candidate => candidate.Type).ThenBy(candidate => candidate.LastSeen).First();
                if (worst.Type < 3 || worst.Type <= node.Type)
                {
                    return null;
                }
                bucket.Remove(worst);
                this._byCid.Remove(worst.Cid);
            }
            bucket.Add(node);
            this._byCid[node.Cid] = node;
            return node;
        }
    }

    /// <summary>
    /// Method that removes a node.
    /// </summary>
    public void Remove(DhtNode node)
    {
        Int32 bucketIndex = GetBucketIndex(this._ownCid, node.CidBytes);
        if (bucketIndex < 0)
        {
            return;
        }
        lock (this._sync)
        {
            this._buckets[bucketIndex].Remove(node);
            this._byCid.Remove(node.Cid);
        }
    }

    /// <summary>
    /// Method that returns up to maxCount nodes whose type is at most maxType, closest to the target first.
    /// </summary>
    public List<DhtNode> GetClosest(Byte[] target, Int32 maxCount, Int32 maxType)
    {
        lock (this._sync)
        {
            return this._byCid.Values
                .Where(node => node.Type <= maxType)
                .Order(Comparer<DhtNode>.Create((first, second) => CompareDistance(target, first.CidBytes, second.CidBytes)))
                .Take(maxCount)
                .ToList();
        }
    }

    /// <summary>
    /// Method that returns all nodes.
    /// </summary>
    public List<DhtNode> GetAll()
    {
        lock (this._sync)
        {
            return [.. this._byCid.Values];
        }
    }

    /// <summary>
    /// Number of nodes in the table.
    /// </summary>
    public Int32 Count
    {
        get
        {
            lock (this._sync)
            {
                return this._byCid.Count;
            }
        }
    }

    private readonly Byte[] _ownCid;
    private readonly List<DhtNode>[] _buckets = new List<DhtNode>[DhtOptions.BucketCount];
    private readonly Dictionary<String, DhtNode> _byCid = new(StringComparer.Ordinal);
    private readonly Lock _sync = new();
}
