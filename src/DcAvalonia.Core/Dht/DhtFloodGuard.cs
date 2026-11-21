namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that drops DHT packets an address sends too often, with the limits per minute StrongDC++ uses, and answers (RES, SND)
/// that this client did not ask that address for within the last three minutes.
/// </summary>
public sealed class DhtFloodGuard
{
    /// <summary>
    /// Method that records that a request went to an address, so its answers are accepted for three minutes.
    /// SCH is answered with RES, GET with SND.
    /// </summary>
    public void TrackRequest(String ip, String command)
    {
        lock (this._sync)
        {
            this._sentRequests[(ip, command)] = DateTime.Now;
        }
    }

    /// <summary>
    /// Method that tells whether a packet with the command from the address is used.
    /// </summary>
    public bool Allow(String ip, String command)
    {
        DateTime now = DateTime.Now;
        if (command == "STA")
        {
            return true;
        }
        if (command == "RES" || command == "SND")
        {
            String request = command == "RES" ? "SCH" : "GET";
            lock (this._sync)
            {
                DateTime sentAt = DateTime.MinValue;
                return this._sentRequests.TryGetValue((ip, request), out sentAt) && now - sentAt < DhtOptions.ResponseWindow;
            }
        }
        Int32 limit = GetLimit(command);
        if (limit == 0)
        {
            return false;
        }
        lock (this._sync)
        {
            if (now - this._windowStart >= TimeSpan.FromMinutes(1))
            {
                this._counts.Clear();
                this._windowStart = now;
                this.RemoveOldRequests(now);
            }
            Int32 count = 0;
            this._counts.TryGetValue((ip, command), out count);
            if (count >= limit)
            {
                return false;
            }
            this._counts[(ip, command)] = count + 1;
            return true;
        }
    }

    /// <summary>
    /// Method that returns how many packets with a request command one address may send per minute. Unknown commands get 0.
    /// </summary>
    private static Int32 GetLimit(String command)
    {
        return command switch
        {
            "SCH" => 20,
            "PUB" => 10,
            "INF" => 3,
            "CTM" => 2,
            "RCM" => 2,
            "GET" => 2,
            "PSR" => 3,
            "MSG" => 10,
            _ => 0,
        };
    }

    /// <summary>
    /// Method that forgets requests older than the answer window. The caller holds the lock.
    /// </summary>
    private void RemoveOldRequests(DateTime now)
    {
        List<(String Ip, String Command)> old = this._sentRequests.Where(entry => now - entry.Value >= DhtOptions.ResponseWindow).Select(entry => entry.Key).ToList();
        foreach ((String Ip, String Command) key in old)
        {
            this._sentRequests.Remove(key);
        }
    }

    private readonly Lock _sync = new();
    private readonly Dictionary<(String Ip, String Command), Int32> _counts = [];
    private readonly Dictionary<(String Ip, String Command), DateTime> _sentRequests = [];
    private DateTime _windowStart = DateTime.Now;
}
