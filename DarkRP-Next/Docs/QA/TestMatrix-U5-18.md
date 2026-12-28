# U5-18: test matrix for Navigation, Input, HUD and Startup (UI-Plan §38)

Mapped 2026-12-23 by reading suite and script sources. Nothing was run for this map.

- **Suite**: offline, `ServerTests/<name>`; stand-ins, so no real keys, rendering or connection.
- **Editor**: a step in `Docs/Team/editor-runs/<name>.sh` (keys routed inside the game, one player, dev session).
- **Real**: needs a client run or a person (`Docs/QA/LocalRun-Checklist.md` rows 23, 35, 36, 55).

| Area | Scenario | Suite | Editor / two-player step | Gap |
|---|---|---|---|---|
| Navigation | Open | MenuKey, InputOrder | leftover `M-opens`; qa.sh shortcuts | none (physical key: LocalRun 23) |
| Navigation | Switch pages | PageShell, PageHome, Pages | leftover U1-44, D-49 | none |
| Navigation | Back (Escape off a page goes to Home) | none | leftover `escape-off-a-page-goes-home` (added, **not run**) | until it runs |
| Navigation | Escape, inner layer first | InputOrder, MenuKey | leftover `first-escape-keeps-menu`, `second-escape-closes` | menu with a sheet or picker open (LocalRun 55); mouse look and cursor afterwards |
| Navigation | Close | MenuKey, InputOrder | leftover, qa.sh | none |
| Navigation | Reopen (last page returns) | Client (notice list, report cover only) | leftover `M-reopens-the-last-page` (added, **not run**) | until it runs |
| Input | Chat | InputOrder (chat key) | leftover `M-in-chat-does-not-open-menu`, `escape-closes-chat` | these two are skipped when the scripted Enter does not open chat |
| Input | Typing | InputOrder, MenuKey, Client | leftover `search-takes-focus` | none |
| Input | Queued focus | InputOrder ("about to take focus"), MenuKey, Client (queued Tab on the ballot) | none | offline only; nothing to add without a way to hold focus in play |
| Input | Conflicting shortcuts | Settings (defaults and Off), Gameplay | u5-08-keys (rebinding) | leftover `conflict-is-named` (added, **not run**) until it runs |
| Input | Controller | n/a | n/a | out of scope (Rulings) |
| HUD | Visibility | HudSettings, HudChildren, UiHud | leftover `HUD-shown`; ui-hud U1-34, U3-55, U6-34 | passenger, camera and scoped weapon HUD (ui-hud says so) |
| HUD | Simultaneous prompts | HudPicks (notices do not hold the ride card back) | ui-hud R-38 (left column and vitals do not overlap) | ui-hud U5-13 stacks banner, wanted, custody, job alert and care offer with overlap checks; a use prompt, notice and vote card together are not stacked; shots need judging |
| HUD | Resizing | none | ui-hud R-38 at 1024x768 and 130% | 2560x1080 added to that step (**not run**) |
| HUD | Replacement (ours replaces Sandbox's) | HudChildren, ObjectiveRows (newer objective replaces) | ui-hud "HUD replaced" (U1-34) | none |
| Startup | Compiled menu | AddonScreens (StartupChecks) | Tools/Multiplayer/Input/startup.ps1 (**never run**) | real client (LocalRun 35) |
| Startup | Package inclusion | Configuration (menu and startup scenes named), Tools/Release checks require MenuScene | none | only a release dry run shows the package; publishing is out of scope |
| Startup | Connection | AddonScreens (JoinChecks), Arrival | startup.ps1 joins again (never run) | real join |
| Startup | Cancellation | AddonScreens (JoinChecks, "after Cancel the menu returns") | startup.ps1 Cancel step (added, **never run**) | real client (LocalRun 35) |
| Startup | Recovery (failed join) | AddonScreens ("a failed join shows the notice and Browse again") | startup.ps1 pictures it (never run) | real failed join |

## Also not covered
- LocalRun 36: startup and loading in high contrast at 130%, then join again. No script step.
- LocalRun 35: startup and loading at 1280x720, 1024x768 and 2560x1080. startup.ps1 uses one size.
- LocalRun 23: `bind f4 rp_help`.

## Can U5-18 close?
No. To close it: (1) run the added `leftover.sh` asserts (row U5-18-nav); (2) run
`Run-Input.ps1 -Only startup` and judge its shots; (3) one client pass of LocalRun 23, 35, 36
and 55.
