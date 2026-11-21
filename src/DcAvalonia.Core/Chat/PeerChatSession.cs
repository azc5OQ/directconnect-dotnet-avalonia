using System.Text;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Net;

namespace DcAvalonia.Core.Chat;

/// <summary>
/// Class that sends private messages over one direct encrypted connection with another client.
/// </summary>
internal sealed class PeerChatSession
{
    /// <summary>
    /// Constructor that stores the connection and the client ID of the client that opened it.
    /// </summary>
    public PeerChatSession(LineConnection connection, String connectingCid)
    {
        this._connection = connection;
        this.ConnectingCid = connectingCid;
    }

    /// <summary>
    /// Client ID of the client that opened the connection.
    /// </summary>
    public String ConnectingCid { get; }

    /// <summary>
    /// Method that sends a message as "CMSG text", with ME1 for a line that starts with "/me ". The connection serializes writes.
    /// </summary>
    public Task SendMessageAsync(String text)
    {
        bool isAction = text.StartsWith("/me ", StringComparison.Ordinal);
        String body = isAction ? text.Substring(4) : text;
        String line = isAction ? $"CMSG {AdcCommand.Escape(body)} ME1\n" : $"CMSG {AdcCommand.Escape(body)}\n";
        return this._connection.SendTextAsync(line, Encoding.UTF8, CancellationToken.None);
    }

    /// <summary>
    /// Method that closes the connection. The read loop of the session then ends.
    /// </summary>
    public void Close()
    {
        _ = this._connection.DisposeAsync().AsTask();
    }

    private readonly LineConnection _connection;
}
