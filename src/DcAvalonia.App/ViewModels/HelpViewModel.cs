namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds the Help page: short explanations, in plain words, of how Direct Connect works where that is not visible in the window,
/// and of the most common reasons why something does not start.
/// </summary>
public sealed class HelpViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that creates the page and its topics. The storage topic names the folders this client uses.
    /// </summary>
    public HelpViewModel(MainWindowViewModel shell) : base(shell, "Help", "IconInfo", false)
    {
        this._topics = this.BuildTopics();
    }

    /// <summary>
    /// Method that builds the topics again when the page is shown, so the folders in "Where the client keeps its files"
    /// are the ones set now, also after the download folder was changed in Settings.
    /// </summary>
    public override void OnActivated()
    {
        base.OnActivated();
        this.Topics = this.BuildTopics();
    }

    /// <summary>
    /// Method that returns the topics in the order they are shown, with the folders the client uses at this moment.
    /// </summary>
    private IReadOnlyList<HelpTopic> BuildTopics()
    {
        String dataFolder = this.Shell.Client.DataDirectory;
        String downloadFolder = this.Shell.Client.Settings.DownloadDirectory;
        return
        [
            new HelpTopic(
                "A download or a file list does not start",
                "Direct Connect uses two kinds of connections. Chat, the user list and searches go through the hub. Files and file lists go directly from the computer of one user to the computer of the other. So a hub can work without problems while a download from one of its users does not start.\n\n"
                + "The usual reasons, most common first:\n\n"
                + "1. You have just connected. Many hubs check a new user for about a minute after login. During that time they pass on no searches and no download requests, and they do not say so. Wait a minute, then try again.\n\n"
                + "2. You and the other user are both in passive mode. Such a connection works only when both routers let it through. See \"Active and passive mode\" below.\n\n"
                + "3. The other user is shown as active, but their router or firewall lets no connections in. Nothing can be changed from your side. Pick another user who has the file.\n\n"
                + "4. The hub lets only registered users download. Such a hub says so in the main chat after login, for example \"You need to be registered to be able to download and search.\" Other hubs require a minimum share and disconnect users below it. Register on the hub, or use another hub.\n\n"
                + "5. The other user's client uploads only to users who share enough. Some FlylinkDC++ users, for example, set a limit such as 20 GB. Such a client still sends its file list, then refuses the files: the queue shows its message, for example \"refused the request: BAN for Share < 20 Gb\", or the connection just closes. Sharing more is the only way around it.\n\n"
                + "6. The other user has no free upload slot. The user list shows an hourglass for such a user on ADC hubs. The download starts when a slot is free.\n\n"
                + "7. The hub belongs to an internet provider. See the next topic.\n\n"
                + "A file in the queue stays on Waiting. A user who does not answer is asked again after 30 seconds, then after 1, 2 and 4 minutes, and then every 5 minutes. Requests to one hub are sent at least 4 seconds apart, at most 15 per minute, because hubs warn and disconnect clients that send more than about 20 per minute. When you and the other user are both passive and the other client cannot connect through both routers, no request is sent, because it cannot succeed. The Retry button asks at once. The log window, opened with Ctrl+L or with the log icon in the status bar, shows each attempt, for example \"Peer connection to … failed\"."),
            new HelpTopic(
                "Registering on a hub",
                "Every hub keeps its own list of registered users. There is no account that is valid on all hubs. Registering means that the hub stores your nick together with a password, so that nobody else can log in with that nick.\n\n"
                + "Many hubs give users who are not registered fewer rights. Common limits are: no downloads and no search, no private messages, no main chat, a waiting time after login, or a limit on the number of hubs you may be on. Such a hub usually says so in the main chat right after login, for example \"You need to be registered to be able to download and search.\" The client cannot see these rules. It only sees that the hub passes no requests on, so a download stays on Waiting.\n\n"
                + "How to register depends on the hub. Its welcome message in the main chat usually says how:\n\n"
                + "A command in the main chat, for example !regme followed by a password you choose. The command differs between hubs: !regme, +regme and !register are common.\n"
                + "A private message to an operator, who registers you by hand. Operators are marked in the user list.\n"
                + "A form on the website of the hub, when the welcome message names one.\n\n"
                + "On hubs that run the hub software Luadch, an operator registers you with the command +reg. The hub bot then sends you the password in a private message, together with the hub addresses. Some hubs accept registered users only and close the connection at login with \"Registered users only.\"\n\n"
                + "After that, the hub asks for the password at every login, and a password field appears at the top of the hub page. To log in without typing it, add the hub to Favorites and enter the password in the favorite entry. The registration belongs to the nick, so use the same nick on that hub every time. Some hubs also require a minimum share or a number of upload slots before they register a user."),
            new HelpTopic(
                "The hub disconnects right after login",
                "Many hubs have rules for the users they keep: a minimum share size, a number of upload slots, a limit on the number of hubs you are on, or the client names they accept. A user who does not meet such a rule is disconnected right after login. The reason is a line in the hub chat, for example \"You share 0.00 B but minimum allowed is 10.00 GB\". Some hubs also send the client to another address, or back to their own address.\n\n"
                + "The client connects again after a pause of 10 seconds, then 20, 30 and up to 60 seconds. The pause starts again at 10 seconds only after a login that lasted two minutes. Up to three redirects in a row are followed at once. A redirect back to the same address, and every further redirect, waits for the same pause.\n\n"
                + "To stop the attempts, close the hub. To stay on such a hub, meet its rule, for example by sharing more."),
            new HelpTopic(
                "A search finds nothing",
                "The usual reasons:\n\n"
                + "1. You have just connected. Many hubs pass on no searches of a new user for about a minute.\n\n"
                + "2. The hub refuses the search. Many hubs refuse searches shorter than four characters, and some refuse searches from users who share less than a set size or are not registered. The hub says so in its chat, for example \"Minimum search length is 4 characters.\" The Search page shows such lines of the hubs under its status line for ten seconds after the search.\n\n"
                + "3. Your client is in passive mode. The results then come through the hub, and most clients send at most 5 results per search to a passive user, so a search returns fewer results than in active mode.\n\n"
                + "4. A search by name finds a file when every word appears in its name or in the names of its folders. A search by TTH finds only files with exactly that hash."),
            new HelpTopic(
                "Hubs of internet providers",
                "Some hubs are run by an internet provider for its own customers. The users of such a hub have addresses inside the network of that provider, and these addresses cannot be reached from the rest of the internet.\n\n"
                + "On such a hub you can log in, chat and see the user list, but file lists and downloads from most users do not start.\n\n"
                + "The description of a hub in Explore hubs often names the provider or its network. Use such a hub only when you are a customer of that provider."),
            new HelpTopic(
                "Active and passive mode",
                "The mode decides which client can accept a direct connection. It does not decide who downloads. Files and file lists never go through the hub: for each transfer one client opens a direct connection to the other, and once it is open, either client can download from the other or upload to it. A user in passive mode downloads from users in active mode and also uploads to them. The mode is set in Settings, Connection.\n\n"
                + "Active mode: other clients can open a connection to you. For this the TCP port and the UDP port shown in Settings, Connection must be forwarded in your router to this computer. To start a transfer, a client in active mode asks the other client through the hub to connect to its address (the command $ConnectToMe on NMDC hubs, CTM on ADC hubs).\n\n"
                + "Passive mode: your client opens connections but cannot accept them. It works behind every router without any setup. To start a transfer, a client in passive mode asks the other client through the hub to send its address ($RevConnectToMe, RCM), and then connects to that address.\n\n"
                + "The four combinations:\n"
                + "You active, the other user active: works. Either client opens the connection.\n"
                + "You active, the other user passive: works. The other client connects to you.\n"
                + "You passive, the other user active: works. Your client connects to the other user.\n"
                + "You passive, the other user passive: the basic protocol has no way to connect. Only NAT traversal, described below, can open a connection.\n\n"
                + "Automatic is the mode the client starts with. At start the client asks the router to open the two ports, with the protocols NAT-PMP and UPnP. When the router does it, the client works in active mode. When the router does not answer or refuses, the client works in passive mode. The status bar and Settings, Connection show which of the two is in use. Many routers have this function turned off. In the router settings it is usually named UPnP.\n\n"
                + "Two passive users: the client tries a direct connection in this case too, when the other client supports it. The name of the method is NAT traversal. Both clients open a connection to each other at the same moment, each from the port of its hub connection. Each router lets the connection of the other side in, because it has just seen an outgoing connection to that address. It works when both routers keep the port number of outgoing connections. Many home routers do. Many networks of mobile and cable providers do not. An attempt takes up to 12 seconds, and when it fails the file stays on Waiting. AirDC++ 4.30 in passive mode answers the request with port 0, to which no connection can be opened. The client then makes no attempt, and the download queue shows this reason. Settings, Connection turns NAT traversal off.\n\n"
                + "Searches: in active mode the results come to your client directly over UDP. In passive mode they come through the hub, and most clients send at most 5 results per search to a passive user, so a search returns fewer results. Clients in passive mode usually do not answer searches of other passive users, since a download could follow only through NAT traversal. StrongDC++, ApexDC++ and FlylinkDC++ answer them when both clients support NAT traversal, and this client does the same. Many hubs do not pass such searches on to passive users at all. Settings, Connection turns these answers off and sets how many results the client sends for one search: 10 to a user in active mode and 5 to a user in passive mode, as DC++ does.\n\n"
                + "IPv6: when an ADC hub is reached over IPv6, connections to other users of that hub who have IPv6 use IPv6 too. IPv6 has no address translation in the router, so a connection between two passive users succeeds more often than over IPv4. The automatic opening of ports covers IPv4 only. On a hub reached over IPv6 the client works in active mode only when Active is set by hand and the firewall of the router lets the two ports in over IPv6.\n\n"
                + "The plug in the user list shows the mode of each user. A crossed, dim plug means passive."),
            new HelpTopic(
                "Extras a hub can offer",
                "Some hubs offer more than chat, search and the user list. The client uses the extras below. Each has a checkbox in Settings, Connection, and a change applies to hubs connected after it is saved.\n\n"
                + "Hub commands: a hub can define its own menu entries, for example to show the hub rules or, for operators, to remove a user. They are listed under Hub commands when you right-click a user in the user list or the hub in the sidebar. An entry sends a text to the hub in your name. The hub wrote that text, and the tooltip of the entry shows it. Some entries first ask for a line of text, for example a reason.\n\n"
                + "Compressed data: a hub can send long groups of lines, such as the user list at login, compressed. This needs fewer bytes and changes nothing in the window. The method is named ZPipe on NMDC hubs and ZLIF on ADC hubs.\n\n"
                + "Bloom filter: an ADC hub can ask your client for a bloom filter. That is a short bit pattern made from the hashes of your shared files. With it the hub passes a search for a file hash on only to clients that can have the file, so your client gets fewer searches. The filter contains no file names. It does let the hub test whether you share a file with a given hash, without a search.\n\n"
                + "Extended search: on ADC hubs the client understands searches that name a group of file types, leave out extensions, look at the file name only or limit the modification time. Other clients send such searches. This client answers them and does not send them itself."),
            new HelpTopic(
                "NMDC and ADC, the two kinds of hubs",
                "Direct Connect has two protocols, which are the two sets of rules a hub and a client use to talk to each other. A hub uses one of them. The start of the hub address shows which, and so does the Protocol column in Explore hubs:\n\n"
                + "dchub://  NMDC\n"
                + "nmdcs://  NMDC, with the connection to the hub encrypted\n"
                + "adc://  ADC\n"
                + "adcs://  ADC, with the connection to the hub encrypted\n\n"
                + "This client supports both, and there are no others on Direct Connect. Chat, search, file lists and downloads look the same in the window on both. The differences are these:\n\n"
                + "NMDC is the older protocol and most hubs use it. A user is known by the nick only, so a user who changes the nick looks like a new user. The hub does not say which text encoding it uses. The client detects it, and the selector in the header of the hub page sets it by hand when letters show wrong. The hub usually does not tell you the addresses of other users, so fewer users have a country flag, and it does not report free upload slots.\n\n"
                + "ADC is the newer protocol. Text is always UTF-8, so letters of every language show correctly. Every client has a client ID (CID) that stays the same on every hub and after a nick change, so blocking or allowing a user also holds on other hubs. The hub tells you the address of users in active mode, their free upload slots and the keyprint of their certificate, which lets the client check that an encrypted connection reaches the right user.\n\n"
                + "The s in nmdcs and adcs only concerns the connection between you and the hub: chat and searches cannot be read on the way. Whether a file transfer is encrypted is a separate matter, see the next topic.\n\n"
                + "A file has the same TTH on both protocols, so a search by TTH finds the same file on hubs of either kind."),
            new HelpTopic(
                "Encrypted connections",
                "The connection between your client and another client is encrypted with TLS when both support it. Many users set their client to accept only encrypted connections, so with encryption turned off these users cannot be used as a source.\n\n"
                + "Encryption is on when the client starts for the first time. Settings, Transfers turns it off. The certificate it needs is created by the client itself and kept in its data folder.\n\n"
                + "The client supports TLS 1.3, 1.2, 1.1 and 1.0, so it also reaches clients from before about 2012, for example StrongDC++ 2.21, which know only TLS 1.0. Both clients use the newest version they share. For old clients whose TLS cannot use the usual certificate, the client keeps a second, RSA certificate."),
            new HelpTopic(
                "A user has no country flag",
                "The flag shows the country of the IP address of a user, and the client only knows the address of some users.\n\n"
                + "Your client talks to the hub, not to the other users, until a file or a file list is transferred. ADC hubs tell everyone the address of users in active mode. NMDC hubs usually tell you only your own address, which is why you can see your own flag and no others.\n\n"
                + "The client also keeps the address of a user after a direct connection with that user or a direct search reply from them. From then on that user has a flag. Flags are on when the client starts for the first time. Settings, Country flags turns them off."),
            new HelpTopic(
                "Client name",
                "Every client tells the hub its name and version. This client sends the name DC++ with its own version. Settings, Client tag sends another name and version.\n\n"
                + "The owner of a hub decides which clients may use the hub. A hub that does not accept a client name or version says so in the hub chat when you connect, and usually disconnects you.\n\n"
                + "When searches return nothing and downloads do not start right after you connected, the reason is usually the check of new users described in the first topic, not the client name. Wait a minute before you change the name."),
            new HelpTopic(
                "Where the client keeps its files",
                "The client keeps everything in its own folder. It writes nothing to your user profile and nothing to the registry.\n\n"
                + $"Settings, lists, the log and the certificate are in:\n{dataFolder}\n\n"
                + $"Downloads go to:\n{downloadFolder}\n\n"
                + "To move the client to another computer or to a new version, copy the data folder into the new program folder. Deleting the program folder removes the client and everything it stored. The download folder can be changed in Settings, Transfers."),
            new HelpTopic(
                "Saving settings",
                "The Settings page lists two groups of sections. The first group holds what hubs and other users see and how the client connects: identity, client tag, connection, transfers, log and hub lists. The second group holds what concerns only this computer: theme, size, fonts, hub chat, layout, upload history, secure delete, country flags and access.\n\n"
                + "A change is kept when you press Save, in the bar at the bottom or with Ctrl+S. A change of the look shows in the window at once as a preview, so you can see it before you decide. Discard changes goes back to the saved state, and so does closing the client without Save.\n\n"
                + "Blocking and allowing users and deleting data in the Access, Upload history and Secure delete sections apply at once."),
            new HelpTopic(
                "How a file is checked",
                "Every file on Direct Connect has a TTH, a hash of its content. A file is downloaded in blocks, and each block is checked against the TTH when it arrives. A wrong block is fetched again, so a damaged transfer does not damage the file.\n\n"
                + "When several users have the same file, different blocks come from up to three of them at the same time. A download continues after a restart with the blocks that are still missing."),
            new HelpTopic(
                "Sharing parts of a file that is still downloading",
                "While a file of 20 MiB or more downloads, the blocks that arrived and passed their check can be downloaded from you by other users. This is called partial file sharing. StrongDC++, ApexDC++, AirDC++ and EiskaltDC++ support it too.\n\n"
                + "It works through searches by TTH. When another user searches for the TTH of a file you are downloading and do not share, your client answers with the list of blocks it has. That user can then download those blocks from you. In the same way, users who are downloading a file you are downloading answer your TTH searches with their blocks. They are added to the file in the queue as sources, and only the blocks they have are requested from them. Such a source is asked again every 5 minutes which blocks it has.\n\n"
                + "Answering shows the user who searched that you are downloading that file. Settings, Transfers turns the answers off. Blocks that other users offer are still used for your downloads.\n\n"
                + "On NMDC hubs the answers go over UDP, so they reach users in active mode only."),
            new HelpTopic(
                "The DHT, sources without a hub",
                "The DHT (distributed hash table) is a network of clients without a hub. StrongDC++ introduced it, and FlylinkDC++ and its successors use it too. Each client stores which users have files whose TTH is close to its own client ID, so the network as a whole knows who has which file.\n\n"
                + "With the DHT on, the client publishes the TTH and size of each shared file of 1 MiB or more, every 5 hours, and of files of 20 MiB or more that are downloading while partial file sharing is on, every hour. For files in the download queue that have no source online, it searches the DHT by TTH and adds the users it finds as sources. A search page that searches by TTH also gets results from the DHT; they have no file name, since the DHT stores only hashes. Searches by name do not reach the DHT.\n\n"
                + "To join, the client needs one node it can reach. Settings, Connection, takes nodes by hand as address:port, and the address of a node list. The nodes found are saved in dht.json in the data folder and used at the next start, for up to 7 days. The node lists StrongDC++ and FlylinkDC++ used no longer answer, so the list address is empty unless you enter one.\n\n"
                + "The DHT uses its own UDP port, 6250 unless you change it. In the mode Automatic the router is asked to forward it too. Other clients can reach a client whose port is closed only after it contacted them. The status line in Settings shows the number of nodes and whether the port is open.\n\n"
                + "Other DHT users see your IP address, the DHT port, your nick and client name, and the TTH and size of your published files, not their names. A node list address gets your client ID and, in active mode, the DHT port.\n\n"
                + "The DHT is off when the client starts for the first time."),
            new HelpTopic(
                "Private messages",
                "A private message normally goes through the hub, which passes it on to the other user. The hub can read and store it.\n\n"
                + "On ADC hubs, when both clients support it, private messages can go directly from one client to the other over an encrypted connection instead. The hub then does not see them. The name of this method is CCPM. AirDC++ supports it, for example. When you open a private chat, the client asks the other client for such a connection. The line under the title of the chat shows which way the messages go: directly over an encrypted connection, through the hub while the connection is being opened, or through the hub and the reason.\n\n"
                + "The direct connection works like the connection for a download: the other user learns your IP address, and when both of you are in passive mode it can fail. When it fails or closes, messages go through the hub again. The client tries again 2 minutes later, when the chat is shown.\n\n"
                + "It needs the encryption of connections with other clients, which is on unless it was turned off in Settings, Transfers. Settings, Connection turns direct private messages off. NMDC hubs have no direct private messages."),
            new HelpTopic(
                "Opening hub addresses and magnet links",
                "The client opens a hub address (dchub://, nmdc://, nmdcs://, adc:// or adcs://) and a magnet link with a TTH (magnet:?xt=urn:tree:tiger:…). A hub address opens the hub. A magnet link starts a search for the file with that TTH, and the results show who has it.\n\n"
                + "Ways to give the client a link:\n\n"
                + "Press Ctrl+V in the window while no text field has the focus, or drag the link text onto the window.\n"
                + "Start the program with the link as its argument, for example: DcAvalonia.exe adcs://hub.example.org:2780\n"
                + "When the client is running already, a second start with a link hands the link to the running client and ends.\n\n"
                + "On Windows the client writes nothing to the registry, so a web browser cannot hand links to it. A shortcut whose target is the program followed by a hub address opens that hub. On macOS the program bundle registers the link types, on Linux the file dcavalonia.desktop does when it is installed, and on Android the app is offered when a link of these types is opened.\n\n"
                + "Settings, Connection turns the opening of links off."),
        ];
    }

    /// <summary>
    /// Topics in the order they are shown.
    /// </summary>
    public IReadOnlyList<HelpTopic> Topics
    {
        get => this._topics;
        private set => this.SetProperty(ref this._topics, value);
    }

    private IReadOnlyList<HelpTopic> _topics;
}
