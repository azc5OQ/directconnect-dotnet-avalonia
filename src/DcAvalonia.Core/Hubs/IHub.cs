using System.Net;
using System.Text;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Interface that the NMDC and ADC hub clients share. The UI and the managers only use this interface.
/// </summary>
public interface IHub
{
    /// <summary>
    /// Method that opens the connection and keeps it open until DisconnectAsync is called.
    /// </summary>
    Task ConnectAsync();

    /// <summary>
    /// Method that closes the connection and stops reconnecting.
    /// </summary>
    Task DisconnectAsync();

    /// <summary>
    /// Method that sends a line to the main chat.
    /// </summary>
    Task SendChatAsync(String text);

    /// <summary>
    /// Method that sends a private message to a user.
    /// </summary>
    Task SendPrivateAsync(HubUser user, String text);

    /// <summary>
    /// Method that sends the password after the hub asked for it.
    /// </summary>
    Task SubmitPasswordAsync(String password);

    /// <summary>
    /// Method that sends a search to the hub.
    /// </summary>
    Task SendSearchAsync(SearchQuery query);

    /// <summary>
    /// Method that answers an incoming search, through the hub or over UDP.
    /// </summary>
    Task SendSearchResultsAsync(IncomingSearch search, IReadOnlyList<ShareMatch> matches);

    /// <summary>
    /// Method that tells a user which blocks of a file this client has (the command PSR of partial file sharing): over UDP to
    /// replyHost:replyPort when both are given, otherwise over UDP to an active ADC user or through an ADC hub. wantsReply asks the user
    /// to answer with its own blocks; the answer can only come over UDP, so it is asked for only in active mode.
    /// </summary>
    Task SendPartialResultAsync(HubUser? user, String replyHost, Int32 replyPort, String tth, IReadOnlyList<(Int32 Start, Int32 End)> blocks, bool wantsReply);

    /// <summary>
    /// Address and port of the hub as this client is connected to it, "ip:port". PSR commands name the hub with it (the field HI).
    /// </summary>
    String EndPointText { get; }

    /// <summary>
    /// Method that asks a user to open a peer connection, with ConnectToMe or RevConnectToMe depending on the mode.
    /// </summary>
    Task RequestPeerConnectionAsync(HubUser user, String token);

    /// <summary>
    /// Method that sends the current nick, share size and slots to the hub again.
    /// </summary>
    Task SendIdentityAsync();

    /// <summary>
    /// Method that switches the text encoding of an NMDC hub. "auto" selects automatic detection.
    /// </summary>
    void SetEncoding(String name);

    /// <summary>
    /// Method that returns a snapshot of the user list.
    /// </summary>
    IReadOnlyList<HubUser> GetUsers();

    /// <summary>
    /// Method that finds an online user by nick.
    /// </summary>
    HubUser? FindUserByNick(String nick);

    /// <summary>
    /// Method that finds an online user by CID. Only ADC hubs know CIDs.
    /// </summary>
    HubUser? FindUserByCid(String cid);

    /// <summary>
    /// Local time of the login to the hub, or null while the hub is not connected.
    /// Many hubs pass on no searches and no connection requests of a user during the first minute after it.
    /// </summary>
    DateTime? LoggedInAt { get; }

    /// <summary>
    /// Method that stores the IP address of an online user that was seen on a direct connection or in a direct search reply.
    /// Hubs often do not send the addresses of other users, so this is the only source for the country flag on those hubs.
    /// </summary>
    void SetUserAddress(HubUser user, IPAddress address);

    /// <summary>
    /// Method that returns the commands the hub defined for a place in the window, in the order the hub sent them.
    /// </summary>
    IReadOnlyList<UserCommand> GetUserCommands(UserCommandContext context);

    /// <summary>
    /// Method that sends a command the hub defined. user is the selected user for commands of the user list,
    /// and answers holds the typed line for each question the command asks.
    /// </summary>
    Task SendUserCommandAsync(UserCommand command, HubUser? user, IReadOnlyDictionary<String, String> answers);

    /// <summary>
    /// Event raised when State changes.
    /// </summary>
    event EventHandler? StateChanged;

    /// <summary>
    /// Event raised when the hub name, topic or address changes.
    /// </summary>
    event EventHandler? InfoChanged;

    /// <summary>
    /// Event raised when a user joins or their data changes.
    /// </summary>
    event EventHandler<HubUser>? UserUpdated;

    /// <summary>
    /// Event raised when a user leaves.
    /// </summary>
    event EventHandler<HubUser>? UserLeft;

    /// <summary>
    /// Event raised when the whole user list is cleared, after a disconnect.
    /// </summary>
    event EventHandler? UsersCleared;

    /// <summary>
    /// Event raised for each main chat line and status line.
    /// </summary>
    event EventHandler<ChatMessage>? ChatReceived;

    /// <summary>
    /// Event raised for each private message.
    /// </summary>
    event EventHandler<PrivateMessageEventArgs>? PrivateReceived;

    /// <summary>
    /// Event raised when the hub asks for a password and none is stored.
    /// </summary>
    event EventHandler? PasswordRequested;

    /// <summary>
    /// Event raised for each search from another user.
    /// </summary>
    event EventHandler<IncomingSearch>? SearchRequested;

    /// <summary>
    /// Event raised for each search result that arrives through the hub.
    /// </summary>
    event EventHandler<SearchResult>? SearchResultReceived;

    /// <summary>
    /// Event raised when another user tells through the hub which blocks of a file it has (partial file sharing).
    /// </summary>
    event EventHandler<PartialSearchResult>? PartialResultReceived;

    /// <summary>
    /// Event raised when another user asks for a peer connection.
    /// </summary>
    event EventHandler<PeerConnectionRequest>? PeerConnectionRequested;

    /// <summary>
    /// Event raised when the hub added or removed commands.
    /// </summary>
    event EventHandler? UserCommandsChanged;

    /// <summary>
    /// Normal form of the hub address.
    /// </summary>
    String Address { get; }

    /// <summary>
    /// Hub name, or the address until the hub sends its name.
    /// </summary>
    String Name { get; }

    /// <summary>
    /// Hub topic or description.
    /// </summary>
    String Topic { get; }

    /// <summary>
    /// Connection state.
    /// </summary>
    HubState State { get; }

    /// <summary>
    /// Whether the hub speaks ADC.
    /// </summary>
    bool IsAdc { get; }

    /// <summary>
    /// Nick of the local user on this hub.
    /// </summary>
    String OwnNick { get; }

    /// <summary>
    /// Whether the local user has operator rights.
    /// </summary>
    bool IsOperator { get; }

    /// <summary>
    /// Whether the local user logged in with a password.
    /// </summary>
    bool IsRegistered { get; }

    /// <summary>
    /// Text encoding of the hub.
    /// </summary>
    Encoding Encoding { get; }

    /// <summary>
    /// Encoding for display, for example "Auto: windows-1251".
    /// </summary>
    String EncodingName { get; }

    /// <summary>
    /// Encoding setting value: "auto" or an encoding name.
    /// </summary>
    String EncodingSetting { get; }

    /// <summary>
    /// Whether the user can change the encoding. ADC hubs always use UTF-8.
    /// </summary>
    bool CanChangeEncoding { get; }

    /// <summary>
    /// IP address of the local user as the hub sees it, or null when unknown.
    /// </summary>
    String? OwnIp { get; }

    /// <summary>
    /// Number of online users.
    /// </summary>
    Int32 UserCount { get; }

    /// <summary>
    /// Total share of all online users.
    /// </summary>
    Int64 TotalShare { get; }
}
