# Addons shot list
Commit the code is at: HEAD (needs 0ca1057, 9903bb6 and the U4-39 "What's changed" commit or later)
UI-Matrix rows: Startup, Loading, Intro, What's changed, Ballot (Docs/QA/UI-Matrix.md, "Startup, civic and build")

What changed since the last shots (9fd867f): stylesheets moved to Theme tokens with no visual change intended (0ca1057, 9903bb6); a new "What's changed" card for returning players (shots 12, 13); intro and startup guide list every key from `DrnControls` (fe0ad98); startup, intro and joining text say Inventory (41b72d3); joining dot and track radii and the intro skip hover come from Theme tokens (42bd445). Earlier evidence: `Docs/Team/evidence/addons/README.md`.

## Setup (once)
- console: `rp_dev_session 1` (after play starts; it keeps overlays open without window focus).
- The startup and joining views live on the menu scene and in a real join, so in the dev session they are mounted on a screen panel by `run_csharp`.
  Use as `parent` the `Panel` of any screen `PanelComponent` in the play scene, for example `var parent = Game.ActiveScene.GetAllComponents<Sandbox.PanelComponent>().First( c => c.Panel.IsValid() ).Panel;`. Delete the mounted view after its shots (`view.Retire()` for startup, `v.Delete()` for joining).
- 130%: interface scale applies to the M menu and city overlays (Intro, Ballot). Startup and joining ignore it (seen in round 2). `ui_screenshot` crops scaled content, so take 130% shots with `camera_screenshot` as before.

## Shots
| id | Screen · state | How to reach it (rp_dev_* / run_csharp / open command) | What must be true (pass rule) |
|---|---|---|---|
| 01 | Startup · main | `DarkRPNext.Client.DrnStartupView.Mount( parent, () => true, new DarkRPNext.Client.DrnStartupView.Actions( () => Log.Info("servers"), () => Log.Info("back"), () => Log.Info("settings"), () => Log.Info("controls") ) );` | Only "DarkRP Next" branding; title, Browse servers, Getting started, Settings and Controls as one centred column; Settings/Controls the same height as the other buttons; no old text. |
| 02 | Startup · failed join | as 01 with `Notice: "Couldn't join the city. Check your connection, then browse for a server and try again."` as the 5th Actions argument (retire 01's view first: `view.Retire()`) | Notice sits above Browse servers, readable in every theme (it was dark-on-dark in Gray before c6eabaf). |
| 03 | Startup · getting started | on 01, call the Getting started button's handler (click event on the `secondary` button, or `Select( epoch, Help )` via reflection) | Key list shows the player's bindings from `DrnControls`: M for the city menu (Jobs, property, inventory, settings and help), Q, C, hotbar 1 (2 and 3 alike), the scoreboard key. Says Inventory, never Equipment. Back button at the bottom, nothing clipped at 1024×768. |
| 04 | Loading · joining | `var v = parent.AddChild<DarkRPNext.Client.DrnJoiningView>(); v.StyleSheet.Load( "/Roleplay/Client/Interface/Loading/DrnJoiningView.razor.scss" );` | "DarkRP Next" title, progress sweep and round dot, one tip, Cancel. Tip text says Inventory and "Settings · Controls" where it names keys. Dot and track ends fully rounded (42bd445). |
| 05 | Intro · first card (1 of 5, "Welcome to Downtown") | console `rp_intro` | Back disabled, Next accent; key chips are the player's bindings: the four move keys on one row, Use. |
| 06 | Intro · cards 2–4 ("The city menu", "Inventory and gear", "Building") | from 05, call Next (`nextButton` click) once per card | Card 2: M row "Jobs, property, inventory, settings and help."; F4 shown only as the bind hint. Card 3: says Inventory (never Equipment); Armour row "Drag armour onto its slot on the Inventory page to wear it."; hotbar slots as one range ("1 – 0" by default); hotbar 1 switch key. Card 4: Q, C and Undo keys. Rows never clip at 1024×768 or 130%. |
| 07 | Intro · last card (5 of 5, "Rules and help") | Next until the last card | Scoreboard key (Tab by default); Next reads as the finish action; all five page dots visible; skip hover colour is the raised hover token (42bd445). |
| 08 | Ballot · open | `DarkRPNext.Client.CivicBallotView.TryCreate( System.Guid.NewGuid(), "Should the park open at night?", new[] { new DarkRPNext.Client.CivicChoice( "yes", "Yes, open at night" ), new DarkRPNext.Client.CivicChoice( "no", "No, keep it closed" ), new DarkRPNext.Client.CivicChoice( "later", "Ask again next term" ) }, RealTime.NowDouble + 120, out var view ); DarkRPNext.Client.CivicBallotPanel.TryOpen( view, ( id, key ) => Log.Info( $"vote {key}" ) );` | One-line rows, radio marks on the right, Vote disabled until a choice, the clock as a muted "Voting closes in 2 min" badge. |
| 09 | Ballot · choice picked | click choice 2 (its button's click event) | Accent border plus check on the right; the row keeps its exact size; Vote enabled. |
| 10 | Ballot · voted | from 09, click Vote | Panel closed; chat line "Vote sent."; the log shows `vote no`. |
| 11 | Ballot · closed | open as 08 with `RealTime.NowDouble + 5`, wait 6 s | Panel closes by itself, silently (no chat line, no error). |
| 12 | What's changed · open (U4-39) | console `rp_dev_changes` (dev session only; shows a sample notice) | One Theme card (DrnCard) centred over the scrim: title "What's changed", subtitle "19 December", three lines of wrapped text, then "More in Help" and "Got it" (primary) right-aligned. Nothing clipped at 1024×768 or 130%; readable in Gray, Golden Dawn and high contrast. |
| 13 | What's changed · buttons | from 12: click "Got it"; run `rp_dev_changes` again, click "More in Help" | "Got it" closes it; "More in Help" closes it and opens the city menu on Help. |

Sizes, scale and looks: all shots at the defaults (1920×1080, 1024×768, 2560×1080; 130%; Gray or Golden Dawn; high contrast), except:
- 01, 02 and 04 at 130%: one shot each is enough (scale doesn't apply; round 2 saw them unchanged).
- 10 and 11: one size (1920×1080), default look; they check behaviour, not layout.
- 13: one size, default look.
- Ballot themes (08, 09) were never seen in Gray or Golden Dawn: please include both.

## Buttons to click (through their handlers)
- Startup: Browse servers, Getting started, then Back from the guide, Settings, Controls (each logs its name from the Actions above; the view retires on Browse/Back/Settings/Controls, so mount again between them).
- Intro: Next through every card, Back once, Close (skip) on the last card.
- What's changed: Got it, More in Help (shot 13).
- Ballot: a choice, Vote, Close (on a fresh ballot).

## Not seen here (needs real keys, focus or a second player)
- Real join, failed connection and the Cancel button during a real join (Loading); Startup buttons on the real menu scene.
- Intro and Ballot keys: Esc, arrow keys, 1–3, Enter.
- A ballot opened by a real Voting poll from the server (needs a dedicated host and a poll).
- The automatic showing of What's changed to a returning player (rejoin with the introduction seen and a server darkrp/changes.json): the dev session skips the launcher on purpose; LocalRun row LR-A3.
