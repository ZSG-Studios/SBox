# Activities shot list
Commit the code is at: HEAD (Activities 1b16448 module, 70c6606 DrnActivitiesCard, dbced29 wheel on DrnControl.Emotes, 504ca6b event registration and attendance, 172e6d2 AFK release via Server and dev `skip`)
UI-Matrix rows: none yet. Asked QA v2 to add "Activities card (Home)" and "Emote wheel (HUD)" plus "AFK warning / away (toasts)".

The card is not on Home until UI Home mounts it, so shots 01–08 mount it on the HUD canvas with the probe below. Toasts are drawn by HUD's DrnNotices; layout faults in toasts go to HUD v2. The emote wheel is mine.

## Setup (once)
- console: `rp_dev_session 1`, press Play, wait for the player to spawn.
- console: `rp_activities_status` → log shows `rules from defaults` and one visitor. Re-run it any time to confirm the state.
- run_csharp (mount the card for shots 01–08; remove after):
  ```csharp
  var canvas = Game.ActiveScene.Get<HudLayer>().Canvas;
  var card = canvas.AddChild<DarkRPNext.Client.DrnActivitiesCard>();
  card.Style.Position = PositionMode.Absolute; card.Style.Left = Length.Percent( 30 ); card.Style.Top = Length.Percent( 15 ); card.Style.Width = Length.Percent( 40 );
  card.AddClass( "drn-shotcheck" );
  ```
  Remove: `foreach ( var p in Game.ActiveScene.Get<HudLayer>().Canvas.Children.Where( c => c.HasClass( "drn-shotcheck" ) ).ToList() ) p.Delete( true );`

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Card · citizen, nothing running | fresh Play, card mounted | Title "Activities"; one upcoming event row: "Rush hour · starts in …" with detail "Not open to your job.", or, within 30 min of the City meetup, "City meetup · starts in …" with a Register button (any job may register); one row "City prize draw · opens in …" ($500 to win · open for 10 min); no challenge rows (Citizen has none). Countdowns tick each second |
| 02 | Card · job challenges | `rp_dev_activities job drn.courier` | Adds three rows: "Work a 30 minute shift", "Work 5 hours this week", "Make 5 deliveries", each with a progress bar at 0, detail "0/30 minutes worked · $250 · daily, resets in …" |
| 03 | Card · challenge done and paid | `rp_dev_activities record delivery 5` | Toasts "Challenge complete: Make 5 deliveries…" then "$300 to bank · Make 5 deliveries"; that row shows a green "Paid" badge instead of the bar; row height unchanged |
| 04 | Card · event running | `rp_dev_activities now` | Toasts "Rush hour has started…" and "City prize draw is open…"; event row "Rush hour · ends in 19:5x" with a progress bar and detail "0/10 minutes worked · $150 · challenges count ×2" |
| 05 | Card · draw open, can enter | (after 04) | Draw row "City prize draw · $500", detail "0 entries · closes in 9:5x", primary "Enter" button at the right |
| 06 | Card · draw entered | click Enter | Toast "You're in the City prize draw…"; the button is replaced by a green "Entered" badge in the same place; detail "1 entry · …" |
| 07 | Card · away, draw refused | `rp_dev_activities reset`, `rp_dev_activities now`, `rp_dev_activities job drn.courier`, `rp_dev_activities idle 900` (do not touch anything) | Toast "You're marked away…"; card subtitle "You're marked away: no progress or entries until you move."; Enter is disabled and the detail ends "· You're marked away." |
| 08 | Card · everything off | `rp_dev_activities off all` | The card draws nothing at all (no empty frame). Then `rp_dev_activities reset` |
| 09 | AFK · warning toast | `rp_dev_activities reset`, `rp_dev_activities idle 600` | Warning-tone toast "You seem to be away. Move or look around within 5:00 or you'll be marked away." |
| 10 | Emote wheel · open (sticky) | `rp_emotes` | Wheel centred on screen, 12 round item boxes evenly spaced, middle reads "Emotes" / "Move the mouse to pick"; nothing else on screen moves |
| 12 | Pose · sit, third person | `rp_emotes sit` | The player sits on the ground, seen from behind (third person); `rp_activities_status` shows pose=sit |
| 13 | Pose · each ground pose and crouch | `rp_emotes sit2`, `sit3`, `sit4`, `crouch`, `guard` (one per shot) | Each is a visibly different pose. Report what each looks like so the labels "Sit back", "Sit low", "Sit wide", "Fists up" can be corrected |
| 14 | Face · smile | `rp_emotes smile` while in 12 | Face changes and returns to normal after about 8 s; the pose stays |
| 15 | Pose · stand up | `rp_emotes stop` | Player stands; the view returns to first person; status shows pose=- |
| 16 | Card · event registration open (504ca6b) | `rp_dev_activities reset`, `rp_dev_activities soon 3` | Row "City meetup · starts in 2:5x", detail "attend 15 min of it · 0 registered · $100 for attending", primary "Register" button at the right. Toast or Events message "City meetup: registration open" |
| 17 | Card · registered | click Register | Toast "You're registered for City meetup. It starts in …"; the button becomes a green "Registered" badge plus a "Cancel" ghost button in one row, same row height; detail "… 1 registered …". "Registering…" may flash in between (disabled) |
| 18 | Card · cancelled | click Cancel, then Register again | Toast "Registration for City meetup cancelled."; back to the Register button and "0 registered"; Register again returns to 17 |
| 19 | Card · registered event running | `rp_dev_activities skip 3` (or wait up to 3 min after 16) | Toast or Events message "City meetup has started" and a private toast "City meetup is on. Stay in the city for 15:00…"; row "City meetup · ends in 29:5x" with an attendance bar at 0, detail "attended 0 min of 15 min · 1 registered · $100 for attending"; no Cancel button |
| 20 | Card · attended | `rp_dev_activities attend 900` | Toast "City meetup: attendance counted."; the bar becomes a green "Attended" badge, detail "attendance counted · …" |
| 22 | AFK · returned to Citizen | `rp_dev_activities reset`, `rp_dev_activities job drn.courier`, `rp_dev_activities idle 900` (do not touch anything) | Toasts "You're marked away…" then "You were returned to Citizen while away…"; the card's "Make 5 deliveries" row is gone (Citizen sees no job challenges); `rp_activities_status` shows job drn.citizen. Dev stand-in only: the real job change is Server's API (not seen) |
| 21 | Messages · Events tab | open M → Messages → Events (Communication) | Event messages for 16 and 19 ("City meetup: registration open", "City meetup has started") are listed |
| 23 | Card · registered event ended | after 20: `rp_dev_activities skip 30` | Toast or Events message "City meetup has ended" with "1 of 1 registered attended"; private toast "Thanks for attending City meetup…" and "$100 to bank · …"; the meetup row is gone and the next upcoming event shows. Console shows `[drn.activities] clock +30 min` |
| 24 | Card · daily reset | after 03: `rp_dev_activities skip 1440` | "Make 5 deliveries" is back to a 0 progress bar (no Paid badge), "resets in" restarts near 24:00:00; row height unchanged |

Sizes and looks: 02, 05, 06, 07, 10, 16, 17 and 19 at all three sizes, 130%, Gray or Golden Dawn, and high contrast. 12–15 at 1920×1080 default only (they check animation, not layout). 03, 04, 09, 18, 20, 21, 23, 24 at 1920×1080 default.

## Buttons to click (through their handlers)
- Card "Enter" (shot 06): `DrnActivities.EnterDraw` → `DrnActivitiesHost.EnterDraw` RPC → dev host.
- Disabled "Enter" in shot 07 must not react.
- Card "Register" (16, 18) → `DrnActivities.RegisterEvent` → `DrnActivitiesHost.RegisterEvent` RPC; "Cancel" (18) → `DrnActivities.CancelEvent` → `DrnActivitiesHost.CancelEvent` RPC.

## Not seen here (needs real keys, focus or a second player)
- The wheel with a hovered slot (needs mouse input), holding the Emotes key (I) to open it, aiming and releasing; clicking a slot in sticky mode; right click / Escape to close; W or Space standing up from a pose.
- Another player's emote and the scoreboard "Away" mark (second player).
- Registrations kept across a dedicated-server restart; the attendance reward in a real bank (LocalRun rows, sent to QA v2).
- AFK kick (dedicated host, second player), draw with 2+ entrants and the winner toast for others, reward payment into a real bank (dedicated host; Business 9e3fa12 added the Reward kind).
