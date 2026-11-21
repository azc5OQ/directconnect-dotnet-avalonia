namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that finds out whether other DHT clients can reach the UDP port of this client. The client adds its port (field FW) to its
/// first packet to each new address; the other client answers with the address and port it saw the packet come from. When three
/// answers arrived, the port counts as reachable if more of them report the own port than another port, as in StrongDC++.
/// </summary>
public sealed class DhtFirewallCheck
{
    /// <summary>
    /// Method that starts a new check, for example after the start or a change of the port.
    /// </summary>
    public void Restart()
    {
        lock (this._sync)
        {
            this._asked.Clear();
            this._answers.Clear();
            this.IsChecking = true;
        }
    }

    /// <summary>
    /// Method that returns true when the next packet to the address asks for the check. Each address is asked once per check.
    /// </summary>
    public bool ShouldAsk(String ip)
    {
        lock (this._sync)
        {
            return this.IsChecking && this._asked.Add(ip);
        }
    }

    /// <summary>
    /// Method that takes an answer: the address and port another client saw. Answers from addresses that were not asked,
    /// and a second answer from the same address, are ignored. It returns true when the answer completed the check.
    /// </summary>
    public bool AddAnswer(String fromIp, String externalIp, Int32 externalPort, Int32 ownPort)
    {
        lock (this._sync)
        {
            if (!this.IsChecking || !this._asked.Contains(fromIp) || this._answers.ContainsKey(fromIp))
            {
                return false;
            }
            this._answers[fromIp] = (externalIp, externalPort);
            if (this._answers.Count < DhtOptions.FirewallResponses)
            {
                return false;
            }
            Int32 balance = 0;
            foreach ((String Ip, Int32 Port) answer in this._answers.Values)
            {
                balance += answer.Port == ownPort ? -1 : 1;
            }
            this.IsFirewalled = balance >= 0;
            this.ExternalIp = this._answers.Values.GroupBy(answer => answer.Ip).OrderByDescending(group => group.Count()).First().Key;
            this.IsChecking = false;
            this.IsKnown = true;
            return true;
        }
    }

    /// <summary>
    /// Whether a check is running.
    /// </summary>
    public bool IsChecking { get; private set; } = true;

    /// <summary>
    /// Whether a check finished.
    /// </summary>
    public bool IsKnown { get; private set; }

    /// <summary>
    /// Whether the last finished check found the UDP port unreachable.
    /// </summary>
    public bool IsFirewalled { get; private set; }

    /// <summary>
    /// Own address as most answers of the last check reported it.
    /// </summary>
    public String ExternalIp { get; private set; } = String.Empty;

    private readonly Lock _sync = new();
    private readonly HashSet<String> _asked = new(StringComparer.Ordinal);
    private readonly Dictionary<String, (String Ip, Int32 Port)> _answers = new(StringComparer.Ordinal);
}
