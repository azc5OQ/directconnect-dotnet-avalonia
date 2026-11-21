namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that holds the limits and times of the DHT, the distributed hash table of StrongDC++ and its successors: a network of clients
/// without a hub, in which each client stores which users have files whose TTH is close to its own client ID. The constants follow
/// StrongDC++. The properties exist so tests can run two clients on one computer with short times.
/// </summary>
public sealed class DhtOptions
{
    /// <summary>
    /// UDP port the DHT uses unless the settings name another.
    /// </summary>
    public const Int32 DefaultPort = 6250;

    /// <summary>
    /// Number of nodes kept per distance range of the node table.
    /// </summary>
    public const Int32 BucketSize = 10;

    /// <summary>
    /// Number of distance ranges: one per bit of a client ID (192 bits).
    /// </summary>
    public const Int32 BucketCount = 192;

    /// <summary>
    /// Number of nodes a search asks at each step.
    /// </summary>
    public const Int32 SearchAlpha = 3;

    /// <summary>
    /// Node type at which a node that does not answer is removed. Type 0 answered recently, each unanswered check adds one.
    /// </summary>
    public const Int32 RemovedNodeType = 4;

    /// <summary>
    /// Number of answers to the firewall check after which the client decides whether its UDP port can be reached.
    /// </summary>
    public const Int32 FirewallResponses = 3;

    /// <summary>
    /// Largest number of nodes saved in dht.json for the next start.
    /// </summary>
    public const Int32 MaxSavedNodes = 50;

    /// <summary>
    /// Smallest shared file that is published, 1 MiB.
    /// </summary>
    public const Int64 MinimumPublishSize = 1024 * 1024;

    /// <summary>
    /// Largest number of publish searches that run at the same time.
    /// </summary>
    public const Int32 MaxStoreSearches = 3;

    /// <summary>
    /// Number of nodes a file is published to: the closest nodes that answered the publish search.
    /// </summary>
    public const Int32 PublishTargets = 10;

    /// <summary>
    /// Largest number of sources stored for one file that other users published to this client.
    /// </summary>
    public const Int32 MaxSourcesPerFile = 50;

    /// <summary>
    /// Largest number of files with published sources kept by this client.
    /// </summary>
    public const Int32 MaxStoredFiles = 10000;

    /// <summary>
    /// Largest number of sources one search result carries.
    /// </summary>
    public const Int32 MaxResultSources = 50;

    /// <summary>
    /// Time between two steps of a search.
    /// </summary>
    public static readonly TimeSpan SearchStepInterval = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Lifetime of a search for nodes.
    /// </summary>
    public static readonly TimeSpan NodeSearchLifetime = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Lifetime of a search for the sources of a file.
    /// </summary>
    public static readonly TimeSpan FileSearchLifetime = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Time after which a shared file is published again.
    /// </summary>
    public static readonly TimeSpan RepublishInterval = TimeSpan.FromHours(5);

    /// <summary>
    /// Time after which a file that is still downloading is published again, since its blocks change.
    /// </summary>
    public static readonly TimeSpan PartialRepublishInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// Time a source another user published is kept. It is longer than the time after which the user publishes it again.
    /// </summary>
    public static readonly TimeSpan SourceLifetime = TimeSpan.FromHours(6);

    /// <summary>
    /// Time after a search or a node list request in which answers from that address are accepted.
    /// </summary>
    public static readonly TimeSpan ResponseWindow = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Age after which the saved nodes in dht.json are not used.
    /// </summary>
    public static readonly TimeSpan SavedStateLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// Time without a packet from a node after which it is checked with a ping.
    /// </summary>
    public static readonly TimeSpan NodeQuietLimit = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Time between two checks of the node table.
    /// </summary>
    public static readonly TimeSpan NodeCheckInterval = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Whether packets from and to private and loopback addresses are used. Other clients drop them, so this is for tests on one computer.
    /// </summary>
    public bool AllowPrivateAddresses { get; init; }

    /// <summary>
    /// Number of nodes in the table before files are published.
    /// </summary>
    public Int32 MinimumNodesForPublish { get; init; } = 3;

    /// <summary>
    /// Time between two runs of the main timer of the DHT.
    /// </summary>
    public TimeSpan TickInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Time between two searches for files of the download queue that have no online source.
    /// </summary>
    public TimeSpan WantedSearchInterval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Time before the same file of the download queue is searched again.
    /// </summary>
    public TimeSpan WantedSearchPause { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Lifetime of a search for the nodes a file is published to.
    /// </summary>
    public TimeSpan StoreSearchLifetime { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Time after the start before the first file is published, so the node table can fill first.
    /// </summary>
    public TimeSpan PublishStartDelay { get; init; } = TimeSpan.FromMinutes(1);
}
