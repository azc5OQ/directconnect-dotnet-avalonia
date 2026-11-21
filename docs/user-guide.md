# User guide

This guide walks through DC++ Avalonia from the first start to sharing your own files. The pictures use the Dark theme. The Android app for tablets has the same interface, so the guide applies there too. On a touch screen a long press opens the context menus.

- [The main window](#the-main-window)
- [Finding and joining hubs](#finding-and-joining-hubs)
- [The hub page](#the-hub-page)
- [Country flags](#country-flags)
- [Private messages](#private-messages)
- [Searching](#searching)
- [Browsing a user's files](#browsing-a-users-files)
- [Downloads and the queue](#downloads-and-the-queue)
- [Deleting downloaded files](#deleting-downloaded-files)
- [Sharing your files](#sharing-your-files)
- [The Uploads page](#the-uploads-page)
- [Who can browse and download](#who-can-browse-and-download)
- [Settings](#settings)
- [Settings for this computer](#settings-for-this-computer)
- [Rearranging the layout](#rearranging-the-layout)
- [The log window](#the-log-window)
- [Keyboard shortcuts](#keyboard-shortcuts)

## The main window

![The main window](images/explore-hubs.png)

The sidebar on the left lists the pages. Explore hubs and Favorites sit at the top. Open hubs, private messages, searches and file lists appear below them as you open them, each with an unread counter. Downloads, Uploads, Share, Settings and Help sit at the bottom.

**Context menus:** right-click a hub in Explore hubs for Connect, Add to favorites, View info and Copy address. Right-click an open hub in the sidebar for View info, Copy address, Reconnect, Disconnect, Add to favorites and Close. View info shows what is known about the hub or the user in one dialog, and Copy puts those lines on the clipboard.

**Help** explains, in plain words, the parts of Direct Connect the window does not show: why a download or a file list may not start, hubs of internet providers, active and passive mode, the two hub protocols NMDC and ADC, encrypted connections, why a user has no flag, the client name, where the client keeps its files, and how files are checked.

![The Help page](images/help.png)

The three buttons next to the title connect to a hub (Ctrl+K), start a search (Ctrl+F) and turn on rearrange mode.

The Transfers panel under the page shows running downloads and uploads. Ctrl+J opens and closes it, and the splitter above it sets its height. The status bar shows the share size, the connection mode and ports, the total download and upload speed, the log button and the Transfers button.

## Finding and joining hubs

**Explore hubs** loads the public hub lists and merges them into one list. The selector next to the filter shows one list at a time or All lists. Type in the filter to search names, descriptions, countries and addresses. Click a column header to sort, for example by Users. Double-click a hub, or select it and press Connect. Add to favorites keeps it in Favorites.

The lists come from nine public sources. Settings, Hub lists changes them.

**Quick connect** (Ctrl+K, or the plug button) takes an address:

| Address | Protocol |
|---|---|
| `dchub://host:411`, `nmdc://host:411` or just `host` | NMDC |
| `nmdcs://host:411` | NMDC over TLS |
| `adc://host:1511` | ADC |
| `adcs://host:1511/?kp=SHA256/...` | ADC over TLS, with the hub's keyprint checked when it is given |

An address without a port uses 411.

**NMDC and ADC:** Direct Connect has two protocols, and a hub uses one of them. The address shows which: `dchub://` is NMDC, `adc://` is ADC, and `nmdcs://` and `adcs://` are the same two with the connection to the hub encrypted. NMDC is the older one and most hubs use it. It knows a user by the nick only, has no fixed text encoding, and its hubs usually do not send the addresses of other users. ADC always uses UTF-8, gives every client an ID (CID) that stays the same on every hub and after a nick change, and its hubs send the address of users in active mode, their free upload slots and the keyprint of their certificate. Chat, search, file lists and downloads work the same on both.

**Favorites** keep hubs with their own nick, password and encoding. Hubs marked Auto connect when the client starts. Recent hubs below the favorites list every hub you logged in to, and they stay there when a hub leaves the public lists.

**Links:** the client opens hub addresses (`dchub://`, `nmdc://`, `nmdcs://`, `adc://`, `adcs://`) and magnet links with a TTH. A hub address opens the hub, a magnet link starts a search for the file. Press Ctrl+V in the window while no text field has the focus, drag the link text onto the window, or start the program with the link as its argument, for example `DcAvalonia.exe adcs://hub.example.org:2780`. When the client runs already, a second start hands its link to the running client and ends. On Windows the client writes nothing to the registry, so a web browser cannot hand links to it; a shortcut to the program followed by a hub address opens that hub. The macOS app bundle and the Linux file `dcavalonia.desktop` register the link types, and on Android the app is offered for them. Settings, Connection turns links off.

## The hub page

![A hub page](images/hub.png)

The header shows the hub name, its state and address, and the text encoding in use. The selector on the right changes the encoding of NMDC hubs. Automatic reads UTF-8 hubs as UTF-8, Russian and other Cyrillic hubs as windows-1251 and other hubs in the code page of your system. The star adds the hub to Favorites, the arrow reconnects and the cross closes the hub.

**Chat:** nicks have stable colors and lines that mention your nick are highlighted. Tab completes a nick. A line that starts with `/me` is sent as an action. Magnet links are clickable and open a search for the file. Settings, Hub chat decides which status lines appear.

**Users:** the list on the right shows each user with indicators, then share size, description and client. While the hub connects and sends the user list, the loading animation shows next to the user count, and in the middle of the list while it is still empty. Type in the filter to find a user by nick, description or client. Double-click a user to open a private chat. The context menu has Browse files, Private message, Copy nick, View info, Allow to browse and download, and Block from my files, see [Who can browse and download](#who-can-browse-and-download).

![The user list with indicators and country flags](images/user-list.png)

Each user row reads from left to right:

| Part | Shows |
|---|---|
| Plug | active mode. A crossed, dim plug means passive mode. Two passive users connect only when both routers let the connection through (NAT traversal). |
| Nick | your own nick is orange and bold, away users are grey |
| Green shield | operator |
| Blue robot | bot |
| Green check | on your allowed list, shown while only allowed users may download |
| Red sign | blocked from your files |
| Orange hourglass | all upload slots of the user are in use, so a download from them waits. ADC hubs report free slots, NMDC hubs do not. |
| Blue up arrow | the user is downloading from you now |
| Green down arrow | you are downloading from the user now |
| Dot | green when the user is present, a hollow ring when away |
| Flag | the country of the user's IP address, when flags are on |

The dots and the flags stay in one column at the right edge, so they line up from row to row. Hover over an indicator to see what it means.

## Country flags

Flags are on when the client starts for the first time, and Settings, Country flags, turns them off. The flag shows the country of the user's IP address. ADC hubs send the address of users in active mode to everyone. NMDC hubs send addresses only when the hub owner allows it, and many send them to operators only. The client also stores the address of a user once it has a direct connection with that user, for a download, an upload or a file list, or gets a direct search reply from them. The flag of such a user appears from then on. Users without a known address get no flag.

The country is looked up **offline**, on your device, in a database file. No IP address is sent to any service, and flags work without internet access. The app comes with the GeoLite2 Country database by MaxMind. Address ranges move between networks and countries every month, so Load your own database file… takes a newer `.mmdb` file, for example GeoLite2 Country from maxmind.com or IP to Country Lite from db-ip.com. The app keeps a copy in its data folder, and Use the built-in database goes back.

![Settings, Country flags](images/country-flags.png)

## Private messages

A private message opens its own page in the sidebar, under the hub it belongs to. The page works like hub chat. An unread counter shows on the sidebar entry until you open the page.

A private message normally goes through the hub, which can read it. On ADC hubs, when both clients support it, the messages go directly to the other client over an encrypted connection instead, and the hub does not see them. The method is named CCPM, and AirDC++ supports it too. The client asks for that connection when the chat page opens. The line under the title says which way the messages go, and why they go through the hub when they do. The direct connection shows your IP address to the other user, as a download does, and needs encrypted connections in Settings, Transfers. When it cannot be opened or closes, messages go through the hub, and the client tries again two minutes later when the chat is shown. Settings, Connection turns direct private messages off.

## Searching

Ctrl+F opens a search page. Type a name or paste a TTH and press Enter. The type selector limits results to audio, archives, documents, programs, pictures, video, folders or TTH, and the size field sets a minimum. Each search runs on all connected hubs.

Results with the same TTH are one row, with the number of users who have the file. Double-click a row to download it from all of them. The context menu has Download, Browse files and Copy magnet link.

Hubs refuse some searches and say so in their chat, for example "Minimum search length is 4 characters." or a minimum share for searching. For ten seconds after a search, such lines of the hubs, their bots and operators are shown under the status line of the search page, with the hub name, so a search without results has a visible reason.

## Browsing a user's files

Browse files in the user list or in search results downloads the user's file list and opens it as a page. Several users' lists can be open at the same time, each as its own page.

The page appears under Peers in the sidebar as soon as the request starts. A loading animation next to the nick means the list has not arrived yet; the tooltip of the entry tells what the request is doing, for example that the client waits for the other user's answer. A green dot means the user is online, a grey dot that the user left the hub, and a red dot that the list did not arrive; the tooltip then gives the reason. The context menu of the entry has Send message and Request the file list again.

![File browser in Details view with three selected files](images/file-list-details.png)

The folder tree on the left shows the shared folders. The content of the open folder fills the right side.

**Tabs:** each page holds tabs, and each tab browses one folder. Ctrl+T or the plus button opens the current folder in a new tab, and Open in new tab opens a selected folder there. The cross on a tab or Ctrl+Shift+W closes it. Ctrl+PageDown and Ctrl+PageUp switch tabs. Clicking a folder in the tree opens it in the active tab.

**Moving around:** Back, Forward and Up work per tab. The path bar shows the folders from the user's root to the open folder, and clicking one opens it. The filter box limits the open folder to matching names.

**View modes:** the five buttons on the right of the toolbar switch the view. The choice is remembered for new tabs.

![The five view modes](images/file-list-view-modes.png)

| Mode | Shows | Shortcut |
|---|---|---|
| Large icons | big icons with the name below | Ctrl+Shift+1 |
| Small icons | small icons in rows | Ctrl+Shift+2 |
| List | small icons in columns, scrolling sideways | Ctrl+Shift+3 |
| Details | a table with name, type, size and TTH, sortable by column | Ctrl+Shift+4 |
| Tiles | medium icons with type and size | Ctrl+Shift+5 |

**Icon size:** the slider left of the view buttons makes the icons smaller or larger, from 50 % to 250 % in steps of 10 %, in all five views. Ctrl with the mouse wheel over the files does the same. The names keep their size, and in Details the icons stop growing at 200 %, so the rows of the table stay the same. The size is remembered for new tabs and new file lists.

Icons and colors show the kind of file: folders, video, audio, images, archives, documents and programs.

![File types in Large icons view](images/file-list-file-types.png)

File lists contain only names, sizes and TTH hashes, so the browser cannot show thumbnails of pictures or videos.

**Selecting:** click selects one entry, Ctrl+click adds or removes one, Shift+click selects a range. The status line shows the number of entries and the size of the selection.

**Context menu:**

| Item | Does |
|---|---|
| Open | opens a folder, or downloads the selected files (also Enter or double-click) |
| Open in new tab | opens each selected folder in a new tab |
| Download | downloads the selection into the download folder |
| Download to… | asks for a folder and downloads the selection there |
| Download this folder | downloads everything in the open folder |
| Search for other sources | starts a TTH search for the selected file |
| Copy magnet link | copies magnet links of the selected files |
| Copy name, Copy path | copies the names, or the paths inside the file list |
| Properties | shows type, exact size, location and TTH (also Alt+Enter) |

Downloaded folders keep their structure in the target folder.

![Tabs and the properties panel](images/file-list-tabs-properties.png)

## Downloads and the queue

The Downloads page has two tabs. **Queue** lists every file waiting or downloading, with progress, status and users. The context menu has Retry, Remove and Open folder. Select several entries with Ctrl or Shift, or all of them with Ctrl+A. Remove, or the Delete key, asks for a confirmation and then takes the selected entries out of the queue: running downloads stop at once, finished entries leave the list, and partial files are overwritten with random data and deleted, see [Deleting downloaded files](#deleting-downloaded-files). Finished files in the download folder stay. Clear finished only removes finished entries from the list, the files stay.

A file is downloaded in blocks. The client first asks the other user for the Tiger tree leaves of the file, one hash per block, and checks each block against its hash when it arrives. A wrong block is fetched again, from another user when the file has one, and a user who sends three wrong blocks is dropped for that file. The blocks that are done are stored in the queue, so a download continues after a restart with only the missing blocks. When all blocks are there, the whole file is checked against its TTH once more. A client that cannot send the leaves is used without the check of single blocks. If such a download fails the final check, the file is wiped and marked as failed, and Retry starts it again. Files go to the download folder set in Settings, Transfers, unless you picked another folder with Download to….

The note under the download folder says which apps can read it. Default puts the folder back to the standard place. The client checks that it can write to a folder before it uses it, and files that are already downloaded stay in the old folder when you pick a new one.

Files from one user download one after another over one connection. Settings, Transfers, Downloads at once limits how many files download at the same time.

**Several users for one file:** a file that several users have comes from up to three of them at once, each sending different blocks. Users per file in Settings, Transfers changes the number, and 1 turns this off. A second user joins a download when you queue the same file from another search result or file list.

**DHT:** the DHT is a network of clients without a hub, introduced by StrongDC++ and used by FlylinkDC++ and its successors. It is off by default; Settings, Connection turns it on. The client then publishes the TTH and size of shared files of 1 MiB or more to the nodes whose client ID is closest to each TTH, and searches the DHT for files in the queue that have no source online. The users found are added as sources, shown with the hub DHT. To join, the client needs one reachable node: a node added by hand as `address:port`, the address of a node list, or the nodes saved in `dht.json` from the last run. The node lists of StrongDC++ and FlylinkDC++ no longer answer. The DHT uses its own UDP port, 6250 by default, which the router is asked to forward in the mode Automatic. Settings shows the number of nodes and whether the port is open.

**Partial file sharing:** users who are downloading the same file can exchange the blocks they already have. When another user searches for the TTH of a file of 20 MiB or more that you are downloading and do not share, your client answers with the list of its checked blocks, and that user can download those blocks from you. Users who answer your TTH searches in the same way become sources of your download, and only the blocks they have are requested from them. Such a source is asked every 5 minutes which blocks it has. StrongDC++, ApexDC++, AirDC++ and EiskaltDC++ support this too. On NMDC hubs the answers go over UDP and reach users in active mode only. Answering tells the user who searched that you are downloading the file; Settings, Transfers turns the answers off.

**Encryption:** connections with other clients are encrypted with TLS when both clients support it. Many users only accept encrypted connections. The client creates its certificate once and keeps it in its data folder. On ADC hubs the keyprint of the certificate is announced, and a client that presents another certificate than the announced one is refused. Settings, Transfers turns encryption off.

**Compression:** file data is compressed with zlib during the transfer when the other client supports it and the file is not in a compressed format already. Settings, Transfers turns it off.

**Registering on a hub:** each hub keeps its own list of registered nicks, each with a password. Many hubs let users who are not registered chat but not download, search or send private messages, and say so in the main chat after login. The welcome message usually says how to register: a chat command such as `!regme <password>`, a private message to an operator, or a form on the website of the hub. Afterwards the hub asks for the password at every login. A favorite entry can store the password, so the client sends it by itself. Help, Registering on a hub, has the details.

**When nothing starts:** a download waits until a user who has the file is online and a connection to that user opens. In passive mode this needs the other user to be in active mode and reachable from the internet, or a NAT traversal that both routers let through. Many hubs also check a new user for about a minute after login and pass no searches or connection requests during that time. Hub owners decide which clients may use their hub, and a hub that refuses a client name or version says so in the hub chat. Settings, Client tag sends another client name and version.

**Hubs of internet providers:** some hubs are run by an internet provider for its own customers. Their users have addresses inside the network of that provider, which cannot be reached from the rest of the internet. On such a hub you can log in, chat and see the user list, but file lists and downloads from most users do not start. The description of a hub in Explore hubs often names the provider or its network.

The Help page of the client lists these cases too.

## Deleting downloaded files

Files you got from other users are never just deleted. The client first writes random bytes over the whole file, one, two or three times, then renames the file to a random name and deletes it. Every delete asks how many times, and starts with 1, which is the default and the fastest.

![The delete dialog asking for the number of overwrites](images/secure-delete.png)

The **Downloaded files** tab on the Downloads page lists everything in the download folder, finished and partial, with its folder, size and time. Select files with Ctrl or Shift, or all of them with Ctrl+A, then:

| Button | Does |
|---|---|
| Delete… (Delete key) | overwrites the selected files with random data and deletes them |
| Copy to… | copies the selected files to a folder you choose, for example outside the app on Android |
| Wipe all… | overwrites and deletes everything in the download folder, and on request the file lists of users you browsed |
| Open folder | opens the folder of the selected file |

The same overwrite runs when you remove a queue entry that has a partial file, and when a finished download fails its TTH check. Settings, Secure delete, sets the default number of overwrites and has the Wipe the download folder button too. A running wipe shows its progress. Stop ends it after the current file. Files that are still in use, such as the file of a running download, are skipped and named in the log.

Overwriting reaches the place where the file is stored now. Solid state drives, memory cards, copy-on-write file systems, snapshots and backups can keep older copies in places an overwrite cannot reach. Full disk encryption protects those copies too.

On Android downloads go to the private storage of the app by default, which other apps and file managers cannot read, and Android deletes it together with the app. Copy to… puts chosen files somewhere else, for example into the shared Download folder, and you can wipe the originals afterwards. To download straight into a shared folder, pick a folder inside Download or Documents with Browse in Settings, Transfers. The note then turns into a warning: other apps can read, copy and change those files, Android can add them to its media library, and secure delete cannot reach copies other apps made. Android 10 and older ask for the storage permission first. Default switches back to the private storage.

## Sharing your files

Nothing is shared until you share it. The Share page adds folders with Add folder or by dropping a folder onto the page. Before a folder is shared the client lists it and asks for confirmation. Drive roots, the client's data folder, your home folder and folders such as `.ssh` get a warning.

Files are shared after they are hashed. Hashes are stored, so each file is hashed once, and Rescan picks up changes. Remove stops sharing a folder.

## The Uploads page

![Uploads page with the speed graph and the request history](images/uploads.png)

The graph at the top shows the total download and upload speed of the last ten minutes, with the totals since the start and the peaks. The graph lives in memory and is gone when the client closes.

Below it is the **upload history**: who asked for which of your files, from which IP address and client, how much was sent, how fast and how it ended. Results are Completed, Interrupted, No free slot, Not shared, Blocked user, Blocked file and Not allowed. Three tabs group the history by request, by file and by user. The filter searches nicks, files, addresses, clients and hubs. The context menu copies nicks, addresses and paths, opens the folder of a file, and has Allow this user and Block this user….

![Upload history grouped by user](images/uploads-users.png)

The history is **off by default**. Turn it on in Settings, Upload history, where you also set how many days entries are kept. Delete history removes the history file from the disk. [Privacy and stored data](privacy.md) has the details.

## Who can browse and download

Settings, Access, chooses between two modes, and you can switch at any time:

| Mode | Who may open your file list and download |
|---|---|
| Everyone, except blocked users | everyone on your hubs, apart from the users you blocked. This is the usual way on Direct Connect. |
| Only allowed users | only the users on your allowed list. Everyone else gets no file list and no files. Switching to this mode stops running uploads to users who are not allowed. |

The status bar shows **Allowed users only** while the second mode is on. Blocking applies in both modes.

**Allowing** a user: Allow to browse and download in the context menu of the user list, Allow this user in the upload history, or Allow next to a refused request.

**Blocking** a user: Block from my files… in the user list, Block this user… in the upload history or in the transfers panel, or Block… next to a refused request. A dialog asks how the client should recognise the user when they come back:

- by client ID (CID) on ADC hubs, which works on every hub and after a nick change, or by the nick on that hub on NMDC hubs,
- or also by IP address, which catches a new nick from the same address and also blocks other people who share that address, for example behind the same router.

![The block dialog](images/block-dialog.png)

A blocked user gets "file not available" for every request, the file list included, and their running uploads stop at once. Their client then usually drops you as a source.

**Blocking one transfer:** right-click a running upload in the transfers panel and pick Block this transfer. The upload stops and that file is refused to that user until the app closes. Their other requests still work.

![Settings, Access](images/access-settings.png)

The Access section lists the allowed users, the blocked users, the files blocked until the app closes and the refused requests since the app started. Remove, Unblock and Allow again undo an entry. Each refused request shows the hub, the address, the file and the reason, with Allow and Block… buttons, so in the allowed-only mode you can let in the people who ask.

## Settings

![Settings with unsaved changes](images/settings.png)

Settings holds what hubs and other users see. Pick a section on the left. Changes apply after Save in the bar at the bottom, or Ctrl+S. The bar shows when there are unsaved changes, and Discard changes restores the stored values. Unsaved changes stay when you switch to another page and back.

| Section | Contains |
|---|---|
| Identity | nick, description, text after the description, e-mail, and a preview of what other users see |
| Client tag | Standard sends client, version, mode, hub counts and slots. Minimal sends only client and version, which some hubs refuse. |
| Connection | automatic, active or passive mode, NAT traversal, answers to searches of passive users, results sent per search, the extras a hub can offer, opening links, direct private messages, the DHT, TCP and UDP ports, external IP, default NMDC encoding |
| Transfers | download folder with a note on which apps can read it, upload slots, downloads at once, users per file, encryption, compression, partial file sharing |
| Log | minimum level, what is logged, the log file |
| Hub lists | the addresses of the public hub lists, one per line |

**Active and passive mode** decide which client can accept a direct connection. They do not decide who downloads. Files and file lists never go through the hub: for each transfer one client opens a direct connection to the other, and once it is open, either client can download from the other or upload to it. A user in passive mode downloads from users in active mode and also uploads to them.

- **Active mode:** other clients can open a connection to you. This needs the TCP and UDP ports forwarded in your router to this computer. To start a transfer, the client asks the other client through the hub to connect to its address (`$ConnectToMe` on NMDC hubs, `CTM` on ADC hubs).
- **Passive mode:** your client opens connections but cannot accept them. It works behind any router or firewall without setup. To start a transfer, the client asks the other client through the hub to send its address (`$RevConnectToMe`, `RCM`), and then connects to that address.

| You | Other user | Result |
|---|---|---|
| active | active | works, either client opens the connection |
| active | passive | works: the other client connects to you |
| passive | active | works: your client connects to the other user |
| passive | passive | the basic protocol has no way to connect; only NAT traversal (below) can open a connection |

**Searches** depend on the mode too. In active mode the results come to your client directly over UDP. In passive mode they come through the hub, and most clients send at most 5 results per search to a passive user. Clients in passive mode usually do not answer searches of other passive users, since a download could follow only through NAT traversal. StrongDC++, ApexDC++ and FlylinkDC++ answer them when both clients support NAT traversal, and this client does the same; the checkbox "In passive mode, answer searches of passive users who support NAT traversal" turns this off. Many hubs do not pass such searches on to passive users at all.

**Results per search:** the client sends at most 10 results for one search of a user in active mode and at most 5 for a user in passive mode, as DC++ does. Settings, Connection changes both numbers, from 1 to 50 and from 1 to 20. Results for a passive user go through the hub, so each one adds a line the hub passes on.

Automatic, the mode of a new installation, asks the router at start to open the two ports with NAT-PMP and UPnP. When the router does it, the client works in active mode, otherwise in passive mode. The status bar shows which.

**NAT traversal** is the attempt to connect two passive users. Both clients open a connection to each other at the same moment, each from the port of its hub connection. Each router lets the connection of the other side in, because it has just seen an outgoing connection to that address. It works when both routers keep the port number of outgoing connections, and an attempt takes up to 12 seconds. The checkbox in Settings, Connection turns it off. Hubs running Luadch do not pass the messages for it on, so there it does not work. AirDC++ 4.30 in passive mode answers the request with port 0, to which no connection can be opened; the client then makes no attempt, and the download queue shows this reason.

**IPv6** is used on ADC hubs that are reached over IPv6: the client announces its IPv6 address, and connections to users of that hub who have IPv6 use IPv6. There is no setting for it. The automatic opening of ports covers IPv4 only, so on such a hub active mode needs Active set by hand and the two ports allowed in the IPv6 firewall of the router. On NMDC hubs reached over IPv6 the client works in passive mode.

### Extras a hub can offer

Each of these has a checkbox in Settings, Connection. A change applies to hubs connected after it is saved.

- **Hub commands.** A hub can define its own menu entries, for example to show the hub rules. They are listed under Hub commands in the menu of a user in the user list and in the menu of the hub in the sidebar. An entry sends a text the hub wrote to the hub in your name, and its tooltip shows that text. An entry that needs a line of text, for example a reason, asks for it first.
- **Compressed data.** A hub can send long groups of lines, such as the user list at login, compressed with zlib (ZPipe on NMDC hubs, ZLIF on ADC hubs).
- **Bloom filter.** An ADC hub can ask for a bit pattern made from the hashes of your shared files. With it the hub passes a search for a file hash on only to clients that can have the file.

On ADC hubs the client also answers extended searches of other clients: by group of file types, without given extensions, by file name only, and by modification time. It does not send such searches itself.

## Settings for this computer

![Settings, Theme section](images/local-settings-theme.png)

The second group of sections on the Settings page only concerns this computer. A change of the look shows in the window at once as a preview. Save in the bar at the bottom, or Ctrl+S, keeps the changes and puts all of them into effect. Discard changes goes back to the saved state, and so does closing the client without Save. Blocking and allowing users and deleting data in these sections apply at once.

| Section | Contains |
|---|---|
| Theme | Dark, Light, Dark High Contrast, Nord or Solarized Light, an accent color, compact lists, and the control style |
| Size | the size of the whole interface from 50 to 200 percent (also Ctrl+= and Ctrl+-, Ctrl+0 resets), the chat font size. On a phone, a smaller size fits the tablet layout on the screen. |
| Fonts | interface font and chat font, with a sample in several scripts |
| Hub chat | which status lines appear in hub chat: connection status, hub messages, encoding notices, joins and parts |
| Layout | rearrange mode and reset layout |
| Upload history | recording on or off, days to keep, delete history |
| Secure delete | the default number of random overwrites before a downloaded file is deleted, and the Wipe the download folder button |
| Country flags | flags next to nicks on or off, the country database in use, loading your own database file |
| Access | everyone except blocked users, or only allowed users, and the lists of allowed users, blocked users, blocked files and refused requests |

**Control style** changes the shape of buttons, lists, fields and the other controls, while the theme keeps choosing the colors:

| Style | Look |
|---|---|
| Fluent | the default look of Avalonia, flat and modern |
| SukiUI | rounder controls with soft shadows, from the SukiUI project |
| Aero | the glossy look of Windows 7, from the Aero theme for Avalonia |

A new control style is used after the client is closed and started again, since controls take their shape when they are created. The sidebar keeps its own look in every style.

![The Connection settings in the three control styles](images/control-styles.png)

![Settings, Upload history section](images/local-settings-upload-history.png)

## Rearranging the layout

The layout button next to the title, or Ctrl+Shift+R, turns on rearrange mode. Areas you can move get a yellow dashed border. Drag an area's yellow handle onto another area to swap them. This works for the sidebar, the page and the Transfers panel, for chat and users on hub pages, and for folders and files in the file browser. Escape or the button in the banner ends the mode, and Reset layout restores the default.

## The log window

Ctrl+L or the log button in the status bar opens the log in a see-through window. On Android the log opens as a panel at the bottom of the screen. Drag it by its header and resize it at the edges. Its toolbar has a filter, a background opacity slider, Keep above other windows, Pause, Copy visible lines and Clear. Settings, Log decides what is logged and whether a log file is written.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Ctrl+K | connect to a hub |
| Ctrl+F | new search |
| Ctrl+W | close the current page |
| Ctrl+Tab | next page |
| Ctrl+J | show or hide the Transfers panel |
| Ctrl+L | show or hide the log window |
| Ctrl+Shift+R | rearrange mode on or off |
| Escape | leave rearrange mode |
| Ctrl+= and Ctrl+- | larger and smaller interface |
| Ctrl+0 | interface at 100 percent |
| Ctrl+S | save Settings |
| Tab | complete a nick in chat |

In the file browser:

| Keys | Action |
|---|---|
| Ctrl+T | new tab |
| Ctrl+Shift+W | close tab |
| Ctrl+PageDown, Ctrl+PageUp | next and previous tab |
| Enter | open the selected folder or download the selection |
| Alt+Left or Backspace | back |
| Alt+Right | forward |
| Alt+Up | up to the parent folder |
| Alt+Enter | properties |
| Ctrl+Shift+1 to 5 | Large icons, Small icons, List, Details, Tiles |
| Ctrl+mouse wheel | icons larger or smaller |
