namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that holds one DHT search: the ID searched for (a TTH or a client ID), the nodes that may know about it, closest first,
/// the nodes already asked and those that answered. At each step the search asks the DhtOptions.SearchAlpha closest nodes it has
/// not asked yet; their answers name nodes closer to the ID, so the search comes closer to it with each step.
/// </summary>
internal sealed class DhtSearch
{
    /// <summary>
    /// Constructor that stores what is searched and how long the search runs.
    /// </summary>
    public DhtSearch(String term, DhtSearchType type, String token, TimeSpan lifetime)
    {
        this.Term = term;
        this.TermBytes = Common.Base32.Decode(term);
        this.Type = type;
        this.Token = token;
        this.Lifetime = lifetime;
    }

    /// <summary>
    /// Method that adds a node that may know about the ID, unless it was asked already.
    /// </summary>
    public void AddCandidate(DhtNode node)
    {
        if (this._asked.Contains(node.Cid) || this._candidates.Any(candidate => candidate.Cid == node.Cid))
        {
            return;
        }
        this._candidates.Add(node);
        this._candidates.Sort((first, second) => DhtRoutingTable.CompareDistance(this.TermBytes, first.CidBytes, second.CidBytes));
    }

    /// <summary>
    /// Method that takes up to the given number of the closest nodes not asked yet and marks them as asked.
    /// </summary>
    public List<DhtNode> TakeNext(Int32 count)
    {
        List<DhtNode> next = this._candidates.Take(count).ToList();
        foreach (DhtNode node in next)
        {
            this._candidates.Remove(node);
            this._asked.Add(node.Cid);
        }
        this.LastStep = DateTime.Now;
        return next;
    }

    /// <summary>
    /// Method that records that a node answered.
    /// </summary>
    public void AddResponder(DhtNode node)
    {
        if (!this.Responders.Contains(node))
        {
            this.Responders.Add(node);
        }
    }

    /// <summary>
    /// Method that tells whether the search is over: its lifetime ended, or no node is left to ask and the last step is one
    /// step interval ago, so the answers to it had time to arrive.
    /// </summary>
    public bool IsOver(DateTime now)
    {
        bool isExpired = now - this.StartedAt >= this.Lifetime;
        bool isExhausted = this._candidates.Count == 0 && now - this.LastStep >= DhtOptions.SearchStepInterval;
        return isExpired || isExhausted;
    }

    /// <summary>
    /// The ID searched for, in base32.
    /// </summary>
    public String Term { get; }

    /// <summary>
    /// The ID searched for, as bytes.
    /// </summary>
    public Byte[] TermBytes { get; }

    /// <summary>
    /// What the search looks for.
    /// </summary>
    public DhtSearchType Type { get; }

    /// <summary>
    /// Token that ties answers to the search (field TO).
    /// </summary>
    public String Token { get; }

    /// <summary>
    /// Time the search runs at most.
    /// </summary>
    public TimeSpan Lifetime { get; }

    /// <summary>
    /// Local time the search started.
    /// </summary>
    public DateTime StartedAt { get; } = DateTime.Now;

    /// <summary>
    /// Local time of the last step.
    /// </summary>
    public DateTime LastStep { get; private set; } = DateTime.MinValue;

    /// <summary>
    /// Nodes that answered, in the order the answers came.
    /// </summary>
    public List<DhtNode> Responders { get; } = [];

    /// <summary>
    /// Size of the file, for a publish search.
    /// </summary>
    public Int64 FileSize { get; init; }

    /// <summary>
    /// Whether the published file is still downloading, for a publish search.
    /// </summary>
    public bool IsPartial { get; init; }

    /// <summary>
    /// Token of the search of the user (SearchQuery.Token) the results of a file search belong to. Empty for searches the
    /// download queue started.
    /// </summary>
    public String QueryToken { get; init; } = String.Empty;

    /// <summary>
    /// Client IDs of the sources already reported, so each is reported once.
    /// </summary>
    public HashSet<String> ReportedSources { get; } = new(StringComparer.Ordinal);

    private readonly List<DhtNode> _candidates = [];
    private readonly HashSet<String> _asked = new(StringComparer.Ordinal);
}
