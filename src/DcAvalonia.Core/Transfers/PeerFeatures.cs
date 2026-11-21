namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that holds what the client on the other side of a peer connection supports, as it announced in its handshake.
/// </summary>
/// <param name="SupportsLeaves">Whether the client sends the Tiger tree leaves of a file (the "tthl" request).</param>
/// <param name="SupportsCompression">Whether the client sends data compressed with zlib when asked (the ZLIG feature).</param>
public sealed record PeerFeatures(bool SupportsLeaves, bool SupportsCompression);
