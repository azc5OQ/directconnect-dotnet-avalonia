# Compatibility with other clients

This page lists the Direct Connect clients this client exchanged file lists and files with, the features that were tested against other clients, and what was not tested. The results come from automated test runs on public NMDC and ADC hubs on 20 and 21 November 2026, with version 0.1.0 of this client, and from tests with other clients on local test hubs (see [Tests on local hubs](#tests-on-local-hubs)). A client or feature that is not named on this page was not tested.

## How the tests were run

- The test program logged in to public hubs from the merged hub lists with a random nick. On each hub it asked users of each client for their file list, up to eight requests per client.
- A user's client is named by the tag in the user's description on NMDC hubs, and by the `AP` (application) and `VE` (version) fields of the user info on ADC hubs. Where the tag is not the program name, the tables give both. `Pk` is the client name that NMDC clients send in their `$Lock` command when two clients connect.
- From each received list the test program downloaded one small text file of 1 KB to 2 MB (`.nfo`, `.txt`, `.sfv`, `.md5`, `.cue`, `.log`, `.srt`, `.sub`, `.m3u`, `.ass` or `.diz`). It checked the file against its TTH (Tiger tree hash, the hash that identifies a file on Direct Connect), then deleted it. Files larger than one block were checked block by block.
- This client was in **passive mode** in all runs on public hubs, because incoming connections were not possible in the test setup. A client in passive mode cannot accept connections from other clients. It reaches a user in active mode by asking that user, through the hub, to open the connection. It reaches a user in passive mode only through **NAT traversal**: both clients open a connection to each other at the same moment, which some routers let through.
- The test client **shared nothing**. Some clients refuse users who share nothing or less than a set size (see [Works with limits](#works-with-limits)).

The largest run tried 133 hubs and logged in to 79 of them. It sent 352 file list requests and received 72 lists. Of the 280 requests without a list, 193 went to users who were also in passive mode, 83 went to active users who did not answer, and 4 ended because the user left the hub or for other reasons.

## Clients that work

A client listed here sent its file list, and a file from that list arrived and passed the TTH check, unless the row says otherwise.

### Clients built on DC++ code

| Client (tag) | Versions with a list | Hub protocol | File received, TTH checked |
|---|---|---|---|
| DC++ (`++`) | 0.831, 0.860, 0.880, 0.881, 0.882, 0.883, 0.884, 0.8842-RC3 | NMDC, ADC | 0.831 one block, 0.860 several blocks, 0.883 one and several blocks |
| StrongDC++ (`StrgDC++`, `StrongDC++`) | 2.21, 2.42, 2.43 | NMDC; ADC for 2.42 | 2.21 (2 MB) and 2.42, several blocks |
| ApexDC++ | 1.6.2, 1.6.5 | NMDC | 1.6.2 and 1.6.5, several blocks |
| FlylinkDC++ | r402, r407, r408, r501, r503, r504; 601.23415-beta | NMDC; ADC for r504 and 601.23415-beta | r402, r501, r503, r504, one and several blocks |
| Pulse++K | r503 | NMDC | r503-x64-18404, one block |
| Greylink (`gl++`) | 0.59 | NMDC | 0.59, one block |
| PeLinkDC++ (`pl++`, `Pk=PeLinkDC++v.5.96`) | 5.96 | NMDC | 5.96, one block |
| Ul++ | 2.00 | NMDC | 2.00, several blocks |
| IowaDC++ | 6.66 | NMDC | 6.66, one block |
| SSQLite++ | 2.43.9302 | NMDC | 2.43.9302, several blocks |
| FearDC | 1.3.2.1, 1.3.2.2 | NMDC | 1.3.2.1 one block, 1.3.2.2 several blocks |
| Peerweb DC++ (`PWDC++`) | 0.41 | NMDC | **no file received**: two lists held no small text file, and on the third request the client closed the connection after the file request |
| RDClink | no version in the tag | NMDC | **no file received**: the user had no free slots |

### Other clients

| Client (tag) | Versions with a list | Hub protocol | File received, TTH checked |
|---|---|---|---|
| AirDC++ | 4.30; 2.46 through NAT traversal | NMDC; ADC for 4.30 | 4.30, several blocks |
| AirDC++ Web Client (`AirDC++w`) | 2.11.3, 2.12.2, 2.13.2, 2.14.0, 2.14.1b | NMDC, ADC | 2.13.2, 2.14.0 and 2.14.1b, one and several blocks |
| EiskaltDC++ | 2.4.2 | NMDC, ADC, DHT | 2.4.2, one and several blocks |
| ncdc | 1.25, 1.25.0.10 | NMDC, ADC | 1.25 several blocks, 1.25.0.10 one block |
| ShakesPeer (`SP`, `Pk=ShakesPeer0.9.11`) | 0.9.11 | NMDC | 0.9.11, several blocks |

Users whose description has no client tag also sent lists and files. Their client is not known.

## Features tested against other clients

| Feature | Result |
|---|---|
| File lists | Every list that arrived was read completely, from all clients above. A list that is cut off or has invalid XML is shown up to the point of the error, with the error text. |
| Downloads in blocks | Each block was checked against the Tiger tree of the file. Files of several blocks arrived from the clients marked "several blocks" above. |
| Encrypted connections (TLS) | 29 of 205 connections to other clients in the largest run were encrypted with TLS; the direct private message connections were all encrypted. The clients on these connections include ncdc 1.25, EiskaltDC++ 2.4.2, AirDC++ Web Client 2.14 and FlylinkDC++ r504. |
| NAT traversal on NMDC hubs | In one run 8 lists arrived from users in passive mode: 2 from StrongDC++ 2.42, 2 from StrongDC++ 2.43, 2 from AirDC++ 2.46, 1 from ApexDC++ 1.6.5 and 1 from a user without a client tag. In the same run 18 attempts failed and 91 requests to passive users who announce NAT traversal got no answer. A later test with protocol logging on one hub showed that FlylinkDC++, CommunityDC++, StrongDC++ and ApexDC++ users do answer: they send `$ConnectToMe <nick> <address>:<port>NS`. This client answered with its private address in the local network, because the hub did not send `$UserIP` and no address was set. It now answers with the address another connected hub reported, for example the `I4` field of its own ADC `INF`. With the correct address, the connections to 10 further users on that hub still did not get through the two routers. Whether that depends on the router on the side of this client or on the routers of the other users was not determined. |
| NAT traversal on ADC hubs | A separate test on one ADC hub asked 6 users in passive mode. One list arrived, from StrongDC++ 2.42. The other five, DC++ 0.884, AirDC++ 2.46, FlylinkDC++ 601, ApexDC++ 1.6.5 and CommunityDC++ 601, sent nothing. |
| DHT | EiskaltDC++ 2.4.2 nodes answered: they sent node lists, answered searches, and used encrypted DHT packets with the UDP key. A file list arrived over a connection started through the DHT, encrypted with TLS. Of 9 EiskaltDC++ nodes contacted, 3 answered. FlylinkDC++, StrongDC++ and ApexDC++ users were contacted and none answered DHT packets; the cause was not determined. DC++ and AirDC++ have no DHT, so they do not answer DHT packets. |
| Refusal messages | Refusals that a client sends as `$Error` (NMDC) or `STA` (ADC) are shown in the download queue with the text of the other client, for example the share-size rule of FlylinkDC++ below. A text in UTF-8 is shown correctly. |
| Text encoding of commands between clients | Commands between clients are read as UTF-8, and as the encoding of the hub when they are not valid UTF-8. |
| Searches | Two runs on 35 hubs each, in passive mode, so all results came through the hubs. Results arrived from FlylinkDC++, DC++, AirDC++, AirDC++ Web Client, ApexDC++, EiskaltDC++, StrongDC++, Greylink (`gl++` 0.61), SSQLite++, FearDC, ncdc, Pulse++K, CommunityDC++, HMnDC++, XMDC++, QuickDC and Shareaza 2.7.10.2, and from users without a client tag. In the second run the result lines each hub sent were compared with the results the client returned: every line was read and matched to its search. Where the two counts differ, the same file of the same user answered two searches, with another search token (ADC) or another number of free slots (NMDC). Searches by TTH returned results too. |
| Direct private messages (CCPM) | On 6 ADC hubs the client opened a direct, encrypted private message connection to users who announce CCPM, without sending a message. 22 connections opened, with AirDC++ 4.30, AirDC++ Web Client 2.12.2, 2.14.0 and 2.14.1b, and DC++ 0.871, 0.883, 0.8834 and 0.884. Most other attempts reached no client within 30 seconds; this client was in passive mode, so it depends on the other client accepting the connection. Two DC++ 0.883 users closed the connection right after the TLS handshake, while two other DC++ 0.883 users accepted it. The client shows this as a refusal and sends messages through the hub. |

This client requests files only with `$ADCGET` (NMDC) and `GET` (ADC). It does not support the older NMDC command `$Get`. Every client seen in the tests announced `ADCGet`, so no client needed `$Get`.

## Works with limits

These clients work, but refuse some requests on purpose. The rules are settings of the other user's client, so this client cannot change them.

- **FlylinkDC++ r504-21461** (seen with two users on two hubs): refuses users who share less than 20 GB. It sends `$Error BAN for Share < 20 Gb` followed by a message in Russian. The download queue shows "refused the request: BAN for Share < 20 Gb …" and keeps the user as a source. The file list request to the same users worked; only the file requests were refused. In one more request the client closed the connection after the file request without a message.
- **FlylinkDC++ r503-19865, Pulse++K r503-18404 and Peerweb DC++ 0.41**: send the file list, then close the connection without a message when a file is requested. This was seen only while the test client shared nothing; with a share it was not tested. The download queue asks again after 30 seconds, then with longer pauses up to 5 minutes.
- **Users with no free slots** (seen with Ul++ 2.00, SSQLite++ 2.43.9302 and RDClink): the request waits and is sent again, as with every client.

## Clients that did not work

| Client (tag) | Versions | Result |
|---|---|---|
| Shareaza | 2.7.10.2 | No user answered a connection request, on any hub, in the survey runs and in two separate tests. The requests go through the hub; whether the hub passes them on to Shareaza, or Shareaza receives them and does not answer, was not determined. |
| Envy | 4.0 | Same as Shareaza: none of the 6 requests to active Envy users got an answer. |

## Not tested

- **Clients not seen on any tested hub**: BCDC, BlackLink, BMDC, CzDC, DC#, DCDM++, FreeDC++, IceDC++, microdc2, MLDonkey, RevConnect, Tiger DC++, TkDC++ and Valknut. microdc2, MLDonkey and Valknut are not built on DC++ code, so their behavior cannot be inferred from the DC++-based clients above.
- **Clients seen, but no list received**:
  - LinuxDC++ 1.2.0 and oDC 5.31: 2 requests each, all to users who were also in passive mode.
  - RSX++ and fulDC (`FulDC++`): one or two users each, in passive mode, so the test program did not ask them.
  - QuickDC 0.4.99 (ADC): one request, no answer.
  - CommunityDC++, SkyLinkDC++, TorrentDC++, HMnDC++, DDD++, LDC++ and fglink: every request went to users who were also in passive mode.
- **Active mode on the internet**: incoming connections were not possible in the runs on public hubs, so no other client there has opened a connection to this client. Incoming connections were tested on local hubs with AirDC++ (see [Tests on local hubs](#tests-on-local-hubs)).
- **Uploads to clients other than AirDC++**: on public hubs the test client shared nothing.
- **Direct private messages with clients other than AirDC++**: on public hubs only the opening of the connection was tested; no message was sent to another user.
- **Answers to searches of passive users while this client is passive** (added on 21 November 2026, only when both clients support NAT traversal): tested only between two copies of this client, not yet with StrongDC++, ApexDC++ or FlylinkDC++.
- **Partial file sharing (PSR) in the other direction**: this client answering the TTH search of another client with its own blocks was tested only between two copies of this client.

## Tests on local hubs

A test program runs other clients against an NMDC hub and an ADC hub on 127.0.0.1. The hubs are minimal NMDC and ADC hubs written for these tests. Each client shares a generated folder, and this client checks it twice, once in active and once in passive mode, on both hubs: the user list, the file list, a small file and a 12 MB file of several blocks compared byte by byte with the shared files, a search by name and a search by TTH, and on ADC a direct private message. A client the program can control, through a programming interface, also downloads the file list and a file from this client, searches the share of this client, and sends a private message back. The other clients run in their portable form with their settings in their own folders.

| Client | Result |
|---|---|
| AirDC++ 4.30, active | 38 of 38 steps pass in both modes on both hubs. When this client is active, AirDC++ opens the connections to it, so incoming connections, also with TLS, work. AirDC++ downloads the partial file list and a 3 MB file from this client, and finds that file by a search, with the answer over UDP in active mode and through the hub in passive mode. Direct private messages work in both directions; on NMDC private messages go through the hub in both directions. |
| AirDC++ 4.30, partial file sharing | A copy of this client shares a 24 MiB file, and AirDC++ downloads it with its download speed limited to 400 KiB/s. This client has the same file queued without a source and searches for its TTH. AirDC++ answers with a PSR over UDP naming the blocks it has (in one run block 0 to 64 of 64 KiB), this client adds AirDC++ as a partial source and downloads the first 4 MiB from it. AirDC++ does not send the leaf hashes of a file it is still downloading (`STA 151` for `tthl`). |
| AirDC++ 4.30, passive | With this client active all steps pass. With both clients passive no connection opens, and the lab reports the file list step as not possible (`N/A`): AirDC++ answers the NAT traversal request with port 0 (`$ConnectToMe <nick> 127.0.0.1:0NS` on NMDC, `DNAT … 0` on ADC), to which no client can connect. On the public hubs NAT traversal with AirDC++ 4.30 users did not work either. This client now shows that reason in the download queue instead of naming the routers, and makes no attempt. |

Two faults of this client showed in these tests and are fixed:

- **Partial file lists.** AirDC++ asks for a partial file list when a user browses another user's files: the ADC request type `list`, which lists one folder. This client answered "file not available". It now sends the list as DC++ does: the folder in the `Base` attribute, its files, and its subfolders without content and with `Incomplete="1"`, or with all levels when the request has `RE1`.
- **Connection limit.** A file list, two files and a private message connection to one user within a minute were five connections to the same address and port, and a limit of four per minute refused the last one. The limit now counts open connections and refuses a request while five connections to that address and port are open, as DC++ does.

## Hub behavior seen in the tests

- **Minimum share.** Many hubs disconnect a user right after the login when the share is below a minimum; the tests saw 1 GB, 2 GB and 10 GB. The reason is a chat line of the hub or of its bot, for example "You share 0.00 B but minimum allowed is 10.00 GB". The client connects again after a pause of 10 seconds, then 20, 30 and up to 60 seconds. The pause starts again at 10 seconds only after a login that lasted two minutes.
- **Redirects after a rejection.** One hub sends a user with a too small share a redirect to its own address, and two other hubs redirect to each other. The client follows up to three redirects in a row at once. A redirect to the same address, and every redirect after the third in a row, waits for the reconnect pause.
- **Search rules.** Many hubs refuse searches shorter than four characters and say so in the chat ("Minimum search length is 4 characters."). Some hubs refuse searches from users who share less than 1 MB or 1 GB.
- **Text encoding.** NMDC hubs that do not use UTF-8 send Russian, Ukrainian and Bulgarian text in windows-1251, also inside English lines, for example the name of a hub bot, and also on hubs of other countries, where users write in Russian. Lines that are not valid UTF-8 are read as windows-1251 when most of their letters are in the Cyrillic byte range, or when runs of bytes that look like Russian words outweigh the other runs of such bytes; otherwise they are read in the code page of the system. A run looks like a word when it has three or more bytes, not all the same, and at least half of them are lowercase letters, so ASCII art made of Û, Ü and ß does not count. In a check of 32 NMDC hubs from 12 countries this rule read windows-1251 text correctly on 11 Romanian, Polish, Czech, Dutch, Bulgarian and Brazilian hubs, where the earlier rule, which compared only the number of letters, had shown it as unreadable characters. A hub that has Russian lines in windows-1251 and Western European lines in windows-1252 shows only one of the two correctly; the encoding selector in the hub header sets the code page by hand.
