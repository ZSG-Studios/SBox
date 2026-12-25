# Communication

UI-Plan §27. Private messages, letters, channels, bulletin boards, event messages and the "just spoke" indicator.
Owner: Communication (`Modules/Communication/{Server,Shared}`, `Client/Interface/Pages/Messages`). HUD v2 draws the HUD
pieces from the client API below. Server owners: [Configuration/Communication.md](Configuration/Communication.md).

What already existed and stays as it is: `/team` job chat, `/whisper`, `/yell`, `/me`, `/do`, `/aside`
([TeamChat.md](TeamChat.md)), private server replies (Client UI `PrivateReplies`), city notices and announcements
(UI City, Government), map notices read with `rp_read` ([NoticeboardInteraction.md](NoticeboardInteraction.md)) and the
voice speaking mark on nameplates (Scoreboard).

## For players

Everything lives on one M-menu page, **Messages**, with tabs:

- **Inbox**: conversations with other players. *New* picks anyone in the city. Each conversation has *Mute* (messages
  still arrive, without alerts) and *Block* (they can no longer message you, send letters, or reach you on channels).
  *Clear read* deletes read messages.
- **Letters**: write a letter with a subject. *Post* works while you stand at a mailbox; it reaches the other player's
  mailbox a couple of minutes later, even if they are offline. *Hand over* gives it straight to a player standing next to
  you. When a letter arrives you get a notice; use any mailbox to collect it, then read it here.
- **Channels**: your party, each business you work for, and your job. Lines are not saved; you see what was said since
  you joined (plus a short recent history).
- **Board**: shown after you use a bulletin board. Read notices, pin your own (title and text, up to two per board,
  they stay up for two days) and take yours down. Staff can take any notice down.
- **Events**: event messages from the city (festivals, elections, emergencies) are kept here.
- **Blocked**: your block and mute lists, with Unblock and Unmute.

Mailboxes and bulletin boards are real objects in the city. Press Use on them. There are no floating markers.
The street mailbox, the personal mailbox and the notice board are our own matching models (`models/drn/comms`, built by
`build_post.py` there).
Looking at a bulletin board shows its newest titles (HUD).

Console (bindable, the page is the usual way): `rp_messages` (open the page), `rp_pm <name or SteamID64> <text>`, `rp_p <text>` (party),
`rp_b <text>` (business), `rp_block <name or SteamID64>`.

## Rules the host enforces

- The actor is always `Rpc.Caller`'s own ready profile. Clients send only an action, a SteamID64, one number, short
  texts and an object id.
- Every request is spaced (`RequestIntervalMs`); every send (message, channel line, letter, notice) is spaced
  (`SendIntervalMs`) and capped per minute (`SendsPerMinute`). Refused sends don't count.
  A player muted by staff (`DrnStaffAdmin.IsStaffMuted`) can't send messages, letters, channel lines or notices until the
  mute ends ("You're muted by staff."); reading, collecting, blocking and taking down their own notices still work.
- Texts are cleaned (control and direction-override characters removed, blank lines collapsed) and length-checked.
- Private messages need the recipient online. Letters may wait for an offline player but need an address the sender
  already knows (online now or in their mail). Letters in transit per player are capped.
- Block is checked both ways for messages and letters; blocked senders' channel lines and board notices are hidden.
- Mailbox, board and hand-over requests check distance on the host (`UseRange`) against the named object or player.
- Channel membership is resolved on the host at send time: party (`DrnParties`), business membership
  (`Businesses`/`BusinessBook.MembershipsOf`), exact job id (`Rp.Jobs.TryGetCurrent`, the `/team` rule).
- Storage: one file per player `drn_comms/accounts/<SteamID64>.json`, one per board `drn_comms/boards/<id>.json`.
  A change is written before it is shown. An unreadable file is left untouched and that player or board refuses
  changes (logged) until fixed by hand. Old entries are trimmed (`KeepDays`, `MaxMail`).

## Code map

| Piece | File |
|---|---|
| Wire types, rules, refusal texts, config parser | `Modules/Communication/Shared/DrnComms.cs` |
| Storage and all mail/board logic (pure, testable) | `Modules/Communication/Shared/CommsBook.cs` |
| Host system: requests, limits, channels, sites, pushes | `Modules/Communication/Shared/DrnCommsHost.cs` |
| Dedicated backend: files, policy, map, membership, staff commands | `Modules/Communication/Server/DrnCommsHost.Server.cs` |
| Editor dev session stand-in | `Modules/Communication/Shared/DrnCommsHost.Dev.cs` |
| Client API | `Modules/Communication/Shared/DrnCommsClient.cs` (`DrnComms`) |
| Mailbox and bulletin board components | `Modules/Communication/Shared/DrnCommsObjects.cs` |
| Messages page | `Client/Interface/Pages/Messages/DrnMessagesPage.razor` |

## API for other roles

Host (dedicated server or editor dev session):

- `DrnCommsHost.PostEvent( icon, title, body, audience = null )` saves an event message for each online player in
  `audience` (everyone when null) and toasts it. Returns how many received it. For Government (elections,
  emergencies), Activities (events, draws), City events.
- `DrnCommsHost.SayFor( connection, DrnChannel, businessId, text )`: `/p` (`/party`) and `/b` (`/biz`) typed in chat call this through Server's `DrnChatChannels` hook.
- `DrnCommsHost.Blocks( recipientAccount, senderAccount )`: the chat host (`GameManager.Chat.Server.cs`) uses it in every recipient filter, so a player who blocked someone also stops getting their nearby, whisper, yell, `/team`, `/me`, `/do` and `/aside` lines.
- The chat host refuses all chat from a player muted by staff ("You're muted by staff."), and after a nearby, whisper or yell line calls `DrnCommsHost.Spoke( sender, range )` for the speech mark.
- `DrnCommsHost.Spoke( connection, range )`: the chat handler calls this after relaying a nearby line, so players in
  range see the speech indicator.
- `DrnCommsHost.Refresh()`: push fresh state (channel list) after party, business or job membership changes.

Client:

- `DrnComms.Unread`, `DrnComms.LettersWaiting`, `DrnComms.Changed`: HUD unread badge and "letter waiting" mark.
- `DrnComms.JustSpoke( connectionId )`: true for a few seconds after that player spoke in nearby text chat.
- `DrnCommsVoice` (proximity voice, every client): `Range` (0 = Sandbox map-wide), `IsTalking( connection )` (local player while recording; others while this client hears them), `TalkingNearby()` (players heard talking now, nearest first), `Changed`. HUD draws the speaking indicator from these. `Hears( speaker )` and `OutOfRange()` are for the `SandboxVoice` partial (listener drops, speaker skips players out of range; Staff Admin f82d3b25). With a range set, a dead or spectating player is heard by nobody.
- `DrnComms.LineArrived`: a new channel line (not raised for muted senders). HUD may toast it.
- `DrnBulletinBoard.PreviewLines` / `Count` on a looked-at board: the noticeboard preview.
- `DrnComms.IsBlocked( account )`: Scoreboard or HUD may mark blocked players.
- `DrnComms.OpenLetters()`: open Messages on the Letters tab. Picks no recipient, sends nothing.

Admin console on the dedicated server: `rp_comms_reload`, `rp_comms_status`,
`rp_comms_event "<title>" "<text>" [icon]`.

## Editor dev session

`rp_dev_session 1`, spawn, then `rp_dev_comms <seed | letters | event [title] | channel | board | mailbox | party on|off | staffmute on|off | voice [range] | empty | status>`.
`seed` fills three messages, a letter and an event; `letters` puts a letter at the mailbox; `mailbox` and `board` place
the object 1 m in front of you; `party off` removes the party channel. Nothing is written to disk.

## Old postcards

The old session-only postcards (`cards send <SteamID64> <template>`, CityHelp's postcard screen, `darkrp/postcards.json`)
are retired (PauseReports ruling, R-61). Letters replace them; CityGuide's postcard shortcuts open the Messages page
(through CityHelp, Addons f5338dd). Communication removed the postcard host (`GameManager.Postcards.Server.cs` and its letter
bridge); Server removed the `cards` command and the Session card fields (f431613, 1692e761) and Settings the postcard
policy and its docs (5fc5d976); Client UI removed the CityHelp postcard screens and `drn.cityguide.cards.*` keys (22c437a)
and QA the postcard checks. Nothing of the old postcards is left.

Not part of this: the shop product `papermill.postcard` (an item, with its icon in `DrnItemLook.cs`, market configs and
Commerce/Addons/Configuration tests) stays.
