# Communication shot list
Commit the code is at: HEAD (53e50a7 module and Messages page, 56a921c postcards onto letters, Client UI 2abd1b9 rail entry, Assets b20d110 models)
UI-Matrix rows: none yet. QA (QA Modules) is asked to add "Messages page (Inbox, Letters, Channels, Board, Events, Blocked)", "Mailbox (world object)", "Bulletin board (world object)".

The Messages rail entry is on main (Client UI 2abd1b9, after Character, unread badge); open the page with console `rp_messages` (same as M, rail "Messages"). Toasts are HUD's DrnNotices: layout faults in toasts go to HUD v2. Mailbox and board use Assets' models (b20d110, models/drn/comms/); if a model fails to compile the host falls back to `models/dev/box.vmdl`, so report which one shows.

## Setup (once)
- console: `rp_dev_session 1`, press Play, wait for the player to spawn.
- console: `rp_dev_comms status` → log `[drn.comms] dev: 0 entries, 0 letters waiting, party on`.
- Open the page: console `rp_messages`. (Fallback if the rail is missing at the shot commit: run_csharp below; remove after.)
  ```csharp
  var canvas = Game.ActiveScene.Get<HudLayer>().Canvas;
  var page = canvas.AddChild<DarkRPNext.Client.DrnMessagesPage>();
  page.Style.Position = PositionMode.Absolute; page.Style.Left = Length.Percent( 15 ); page.Style.Top = Length.Percent( 8 );
  page.Style.Width = Length.Percent( 70 ); page.Style.Height = Length.Percent( 84 );
  page.AddClass( "drn-shotcheck" );
  ```
  Remove: `foreach ( var p in Game.ActiveScene.Get<HudLayer>().Canvas.Children.Where( c => c.HasClass( "drn-shotcheck" ) ).ToList() ) p.Delete( true );`
- Switch tabs by clicking the chip, or run_csharp: `Game.ActiveScene.Get<HudLayer>().Canvas.Descendants.OfType<DarkRPNext.Client.DrnTabs>().First().Changed( "Letters" );` (ids: Inbox, Letters, Channels, Board, Events, Blocked).

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Messages · loading | `rp_dev_page_state messages loading` (then `off`); or mount the page within 1 s of Play | DrnPage loading state (hourglass), title "Messages", no tabs content, no old text |
| 02 | Messages · error with Retry | `rp_dev_page_state messages error`, press Retry (stays error), then `rp_dev_page_state messages off` | Error state "Messages didn't load" / "The server didn't answer. Try again." with Retry; Retry turns it to loading again; after `off` the page reloads to the Inbox |
| 03 | Inbox · empty | `rp_dev_session 1`, spawn, `rp_dev_comms empty` | Subtitle "All caught up"; chips Inbox, Letters, Channels, Events, Blocked (no Board); left card "Conversations" with "No messages yet." and a New button; right card empty state "Pick a conversation" |
| 04 | Inbox · populated | `rp_dev_comms seed` | Subtitle "1 unread"; Inbox chip badge 1; two conversation rows: Night Neighbour (unread icon, badge 1, preview of the car alarm text) above Test Mate (preview "You: On my way."), newest first |
| 05 | Inbox · thread open | click the Test Mate row | Row shows the accent border + check mark at the right, same size as before; right card title "Test Mate", subtitle "Not in the city…", Mute and Block buttons; two lines, theirs on the plain surface, "You · just now · On my way." on the raised surface; field + Send at the bottom |
| 06 | Inbox · new message | click New | Right card "New message" with a "Choose a player" select (empty list in the dev session: only you are online) and Send disabled |
| 07 | Inbox · scrolled to bottom | `rp_dev_comms seed` four more times, open Test Mate | The thread scrolls inside the card; the last line is fully visible above the field; nothing clips the field |
| 08 | Letters · not at a mailbox | chip Letters | Card "Write a letter" with subtitle "Go to a mailbox to post…"; To / Subject / letter fields; Hand over and Post disabled; card "Letters" lists "Welcome to the street" (from Night Neighbour) and nothing about waiting |
| 09 | Letters · letter waiting | `rp_dev_comms letters` | Toast "A letter is waiting for you at a mailbox."; Letters chip badge; page subtitle ends "· 1 at a mailbox"; Letters card subtitle "1 letter is waiting at a mailbox…" (no Collect button away from a mailbox) |
| 10 | Mailbox · tooltip and use | `rp_dev_comms mailbox`, look at the box in front of you; then run_csharp `DarkRPNext.DrnComms.OpenMailbox( Game.ActiveScene.GetAll<DarkRPNext.DrnMailbox>().First().MailboxId );` (stands in for pressing Use) | Use tooltip "Harbour Street mailbox · Collect 1 letter"; the page switches to Letters |
| 11 | Letters · after collect at the mailbox | (after 10) | Toast "You collected a letter."; "Spare key" appears in Letters as new; Post is enabled once a recipient, subject and text are filled (the select lists Night Neighbour and Test Mate as offline names) |
| 12 | Letters · letter opened | click "Spare key" | Row selected with the accent border + check mark, same height; the body text shows under it; the New mark goes |
| 13 | Channels · populated | `rp_dev_comms channel`, chip Channels | Chips Party, Harbour Diner, Job; Party selected shows "Test Mate · just now · Anyone near the bank?"; switching chips shows each line; field "Say to Dev Crew" and Send |
| 14 | Channels · empty | `rp_dev_comms party off`, chip Channels, select Job before running channel | "Nothing said here yet." under the chips; with `rp_dev_comms party off` the Party chip is gone |
| 15 | Board · none open | chip Events then look for Board chip | No Board chip until a board is used |
| 16 | Board · populated | `rp_dev_comms board`, then run_csharp `DarkRPNext.DrnComms.OpenBoard( Game.ActiveScene.GetAll<DarkRPNext.DrnBulletinBoard>().First().ObjectId )` | Board chip selected; card "Harbour Street board", subtitle "2 notices"; rows "Room to rent" and "Lost cat" with author · time · "47 h left"; no Take down (not yours); card "Pin a notice" with Title / Notice fields and Pin disabled until both are filled |
| 17 | Board · pinned own notice | fill Title "Test", Notice "Hello", click Pin | Status "Notice pinned."; your row shows "Take down"; Pin card subtitle turns to "You can't pin more…" after a second notice (limit 2) |
| 18 | Board · walked away | move the player 5 m away (run_csharp: `Player.FindLocalPlayer().WorldPosition += Vector3.Forward * -400;`) | Board view shows the empty state "No board open / Walk up to a bulletin board…" |
| 19 | Board look-at tooltip | look at the board | Use tooltip "Harbour Street board · 3 notices" (the HUD preview card is HUD's, C-07) |
| 20 | Events · populated | chip Events | "Harbour festival tonight" row (campaign icon, "… ago"), unread shows "· New"; click opens the body and clears "New"; delete button at the right |
| 21 | Events · new event toast | `rp_dev_comms event` | Toast "Election results at City Hall"; new row on top |
| 22 | Blocked · empty | chip Blocked | Two cards: "Blocked" ("You haven't blocked anyone.") and "Muted" ("You haven't muted anyone.") |
| 23 | Blocked · populated | Inbox › Test Mate › Mute, then Block; chip Blocked | Status "Player blocked."; Test Mate listed in both cards with Unblock / Unmute; Inbox thread for Test Mate shows subtitle "Blocked. Unblock them…" and Send disabled |
| 24 | Messages · server turned off | `rp_dev_comms off`; restore with `rp_dev_comms on` | Empty state "Messages are off / This server has turned messages off." |
| 25 | Staff mute refuses sends | `rp_dev_comms staffmute on`, Inbox › Test Mate, type a line, Send; then `rp_dev_comms staffmute off` | Status "You're muted by staff."; the line is not added to the thread; after off, Send works |
| 26 | Board · loading | `rp_dev_comms board`, open it as in 16, then `rp_dev_page_state messages.board loading` | Board chip selected; empty state "Opening the board" / "Reading the notices…" with the loading mark; no notices, no pin card |
| 27 | Board · error with Retry | `rp_dev_page_state messages.board error`, press Retry, then `rp_dev_page_state messages.board off` | "The board didn't load" / "The server didn't answer. Try again." with a Retry button; while forced, Retry stays on error; after `off` the board reloads to its notices (shot 16) |
| 28 | Proximity voice range reaches the client | console `rp_dev_comms voice 400`, then `rp_dev_comms voice 0`, then `rp_dev_comms voice 1000` | Log lines "[drn.comms] dev: voice range 400; hearing 400" (after the next half-second tick: run `rp_dev_comms status` or repeat the command to see "hearing" follow), then "map-wide (Sandbox); hearing 0", then 1000 / 1000. run_csharp `Game.ActiveScene.GetAll<Sandbox.Voice>().Select( v => v.Distance )` shows 400 after the first, the prefab's 15000 after 0. The talking card itself is HUD shot 31 |

Sizes and looks: 03, 04, 05, 07, 08, 13, 16, 20, 22, 23 at all three sizes, 130%, Gray or Golden Dawn, and high contrast. The rest at 1920×1080 default.

## Buttons to click (through their handlers)
- Inbox: New, a conversation row, Mute/Unmute, Block, Send (dev session: no other player online, so Send stays disabled; seen as disabled), Clear read (header, after reading).
- Letters: Hand over and Post (disabled cases), Collect (shot 11 path), a letter row, delete.
- Channels: each chip, Send (sends to yourself and Test Mate stand-in; line appears).
- Board: a notice row, Pin, Take down on your own notice.
- Events: a row, delete.
- Blocked: Unblock, Unmute.
- Header: Refresh; error state Retry (shot 02).

## Not seen here (needs real keys, focus or a second player)
- Pressing Use (E) on a mailbox or board with the real key; the Messages key (DrnControl.Messages, Settings b7431f3, Off by default; press wired by Client UI).
- A real second player: a message arriving live, hand-over range, "only the intended recipients receive" (LocalRun row), blocked sender's channel lines hidden, letter arrival after LetterMinutes on a dedicated host.
- `/p`, `/b` typed in chat and the speech indicator (waits on Server's chat hook, C-01/C-03).
