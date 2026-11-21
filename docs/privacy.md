# Privacy and stored data

This page lists what other users can see about you, what the client keeps on your computer and how to remove it.

## What hubs and other users see

| Data | Who sees it |
|---|---|
| Nick, description, text after the description, e-mail | everyone on the hub |
| Client tag (client name and version, plus mode, hub counts and slots with the Standard tag) | everyone on NMDC hubs |
| Keyprint of your TLS certificate | everyone on ADC hubs, and every user you have an encrypted connection with. The certificate is the same on every hub, so such a user can recognise your client on another hub or under another nick. Settings, Transfers turns encrypted connections off, and deleting `client-certificate.pem` and `client-certificate-rsa.pem` while the client is closed gives new certificates. |
| Share size and file count | everyone on the hub |
| Names, sizes and hashes of your shared files | anyone who opens your file list |
| Your IP address | the hub, users who connect to you for a transfer, and on ADC hubs everyone, in active and in passive mode: the client asks the hub to fill in the address it sees, as DC++ does, because some hubs refuse a login without it. On an ADC hub reached over IPv6 it is your IPv6 address. |
| The TCP and UDP port numbers of the client | your router, in the mode Automatic: the client asks it with NAT-PMP and UPnP to open the two ports, and to close them when the client exits |
| A bloom filter of the hashes of your shared files | an ADC hub that asks for it. The filter contains no file names. It lets the hub test whether you share a file with a given hash without sending a search. Settings, Connection turns it off. |
| The text of a hub command | the hub, when you choose an entry under Hub commands. The hub wrote the text, and it can contain your nick, the nick of the selected user and a line you typed. |
| Your private messages | the hub, when they go through it. When they go over a direct encrypted connection with the other client (CCPM, on ADC hubs when both clients support it), only the other user; that user also learns your IP address. Settings, Connection turns direct private messages off. |
| Your IP address, the DHT port, nick, client name, and the TTH and size of the files you publish | other DHT users, while the DHT is on (Settings, Connection; off by default). Shared files of 1 MiB or more are published, and files of 20 MiB or more that are downloading while partial file sharing is on. File names are not published. |
| Your client ID, and the DHT port in active mode | the address of a DHT node list, when you entered one and no node is known |
| That you are downloading a file, and which blocks of it you have | every user who searches for the TTH of a file of 20 MiB or more that you are downloading and do not share (partial file sharing). Settings, Transfers turns these answers off. |

Users you block, and users who are not allowed while only allowed users may download, get "file not available" for every request and never see your file list. Settings, Access, has the lists.

Settings, Identity shows a preview of your description and tag. Nothing is shared until you add a folder on the Share page and confirm it.

## What the client stores

On Windows, Linux and macOS the client keeps every file in its own folder. It writes nothing to the user profile: no files in `%APPDATA%`, `~/.config` or `~/Library`, and no registry entries. Deleting the program folder removes the client and everything it stored.

| How the client was started | Data folder | Default download folder |
|---|---|---|
| from a folder build on Windows, Linux or macOS | `data` in the program folder | `downloads` in the program folder |
| from a Linux AppImage | `DcAvalonia-files/data` beside the `.AppImage` file | `DcAvalonia-files/downloads` beside it |
| from a macOS app bundle | `DcAvalonia-files/data` beside `DC++ Avalonia.app` | `DcAvalonia-files/downloads` beside it |
| on Android | the private storage of the app, removed with the app | the private storage of the app |

An AppImage file and a signed macOS app bundle cannot be written to, so their files are kept in a folder beside them. When the folder cannot be written to, for example in `C:\Program Files` or on a read-only disk, the client shows a message and closes. It does not fall back to the user profile. Move the program to a folder you may write to.

To move the client to another computer or to a new build, copy the `data` folder, and `downloads` if you want it, into the new program folder. The build scripts keep both folders when they replace a build in `dist`, and they never put them into a zip or tar.gz archive.

On Android downloads go to the private storage of the app as well, where other apps and file managers cannot read them. Copy to… on the Downloads page copies chosen files out. Settings, Transfers, can point downloads to a shared folder inside Download or Documents instead, and then shows a warning that other apps can read those files. App backup is turned off, so the settings and the hub passwords in them are not copied to a cloud backup.

The environment variable `DCAVALONIA_DATA_DIR` points the client to another folder.

| File | Content | Default |
|---|---|---|
| `settings.json`, `settings.json.bak` | your settings | always |
| `favorites.json` | favorite hubs, including their passwords in plain text | when you add a favorite |
| `queue.json` | the download queue, with the blocks of each file that are already downloaded | always |
| `client-certificate.pem` | the TLS certificate and its private key for encrypted connections with other clients. The key is kept in this file only, not in a key store of the operating system. | when encrypted connections are on |
| `client-certificate-rsa.pem` | a second certificate with an RSA key and its private key, used only with old clients whose TLS library cannot use the first one (elliptic curve keys), for example StrongDC++ 2.21. | the first time such a client connects |
| `hashes.db` | paths and TTH hashes of your shared files, and the Tiger tree leaves of files that are downloading, which are deleted when the download finishes or is removed | when you share or download |
| `dht.json` | up to 50 DHT nodes (client ID, IP address, port) for the next start, used for 7 days | when the DHT is on |
| `link.socket` | on Linux, macOS and Android, the local socket through which a second start of the client hands a link to the running client. It carries no data when the client is closed and is replaced at the next start. On Windows a named pipe does this, which is not a file. | while the client runs |
| `hublists/` | the last copy of each public hub list | always |
| `filelists/` | file lists of users you browsed | when you browse |
| `dcavalonia.log` | the log file | on |
| `uploads.db` | the upload history | off |
| `access.json` | allowed and blocked users: nick, hub, CID, and the IP address when you block by address | when you allow or block someone |
| `country.mmdb` | a country database you loaded | when you load one |

**The log file** is on by default. It records hub connections, peer connections with the other user's nick, searches, share scans and transfers. Failed peer connections include the other side's address. Chat messages and protocol traffic are off by default, and passwords are masked when protocol traffic is logged. Settings, Log turns categories off or stops the file.

**The upload history** is off by default. When you turn it on in Settings, Upload history, it records each request for your files: time, nick, hub, IP address, client, file, bytes sent, speed and result. Entries older than the kept number of days are removed at start. The history stays on your computer and is never sent anywhere.

**The speed graph** on the Uploads page lives in memory and is gone when the client closes. So do the files blocked until the app closes and the list of refused requests.

**Country flags** are on by default, and Settings, Country flags turns them off. The country of an IP address is looked up offline in a database file on your device. No address is sent to any service.

## Removing data

- **Downloaded files:** the Downloads page, Downloaded files, deletes chosen files or the whole download folder. Each file is overwritten with random data one to three times, renamed to a random name and then deleted. Removing a queue entry and a download that fails its TTH check delete their partial files the same way. Solid state drives, memory cards, copy-on-write file systems, snapshots and backups can still hold older copies, which full disk encryption protects.
- **Upload history:** Delete upload history in Settings, or Delete history on the Uploads page, removes `uploads.db` and its journal files from the disk. Turning recording off keeps the entries already stored until you delete them.
- **Allowed and blocked users:** Remove and Unblock in Settings, Access, or delete `access.json` while the client is closed.
- **Log file:** Settings, Log, Open folder shows the file. Delete it while the client is closed.
- **File lists of other users:** delete the `filelists` folder while the client is closed.
- **Everything:** close the client and delete the program folder, or only the `data` folder in it to keep the program.

The build scripts keep their downloads in `.tools` inside the project folder, so deleting the project folder removes them too.
