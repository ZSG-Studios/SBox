# Protection shot list
Commit the code is at: HEAD
UI-Matrix rows: `Build refusal message`, `Build: help and planner`, `Build: tool shortcuts and quick tools`, `Build: physics gun options`, `Build: construction`, `Build: builder access (trusted builder card)`

## Setup (once)
- console: `rp_dev_session 1`
- In the editor you are the host, and Sandbox always lets the host act. So other players' props, city fixtures, grants and limits can't be refused for you here. Those refusals are listed under "Not seen here". The refusal notices themselves are forced with `rp_dev_refusal`, which delivers them on the client exactly as a host refusal arrives (notice, `DrnBuildRefusals.Last`, `Received`).

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 40 | Refusal notice · every code (re-shoot) | `rp_dev_refusal all` (one code every 1.5 s, 1 to 15); shoot each, or `rp_dev_refusal <n>` one at a time | One red notice per code with the exact line from `DrnBuildRefusalNotice.cs`, fully inside the screen at every viewport (the 21:9 shot was cut off before). Codes 11–15 read "City lockdown: spawning is suspended.", "That is too big for this city.", "You can't afford that.", "You've reached this city's prop limit. Remove something first.", "You've reached this city's wiring limit." |
| 41 | Refusal · Building off (real host path) | `rp_dev_building 0`, then spawn any prop from Q · Props; afterwards `rp_dev_building 1` | Nothing is placed; the notice "Building is turned off in this city right now." The console logs no exception. |
| 42 | Refusal notices stacked | `rp_dev_refusal 9`, `rp_dev_refusal 10`, `rp_dev_refusal 15` within 2 s | Three notices stacked, none clipped, newest on top as HUD stacks them |
| 43 | Build help · Refusals | run_csharp: `DrnBuild.TryOpen( DrnBuild.Page.Guide )`, then the Refusals section | Lists every refusal in plain English, with no old guide text |
| 44 | Physics gun options | run_csharp: `DrnBuild.TryOpen( DrnBuild.Page.Physics )` | Populated; toggles are DrnToggle; sizes come from tokens (U1-26, 3a7e5fd); no inline px cut-offs at 1024×768 |
| 45 | Tool shortcuts | run_csharp: `DrnBuild.TryOpen( DrnBuild.Page.ToolShortcuts )` | Shortcut grid and picker inside the shell, centred, consistent gaps |
| 46 | Construction · fallback | run_csharp: `DrnBuild.TryOpen( DrnBuild.Page.Construction )` | The dev host offers no recipes, so it falls back to the Building guide; no blank page, no error |
| 47 | C card · owner labels | spawn a crate from Q, open C, select it; then select a city fixture (any map door or bench) | Crate: owner "You", access "Yours". Fixture: "City", "View only" or "City object" (UI Tools' card, Protection's labels) |
| 48 | Trusted builder card · alone | Q · Utilities · My builds | "No other players online" state; no stray controls |
| 49 | Wiring status | place a Button and a Light (UI Tools shot 22), open C on the Button | The Wiring section shows Used/Limit from `DrnWiring` (0 of 30 by default, 1 of 30 after one link); with `MaxWireLinks` 0 in settings, the section hides |

## Probes (run_csharp, report the values)
- H2-01: `LimitsSystem.MaxPropsPerPlayer` equals the smaller of Sandbox's `sandbox.limit.props` and `RpConfig.Current.MaxProps` (default 50).
- H2-08: spawn 3 crates, then `PropProtection.Get( Game.ActiveScene ).LiveRoots( (long)Connection.Local.SteamId )`. The host isn't tracked, so expect 0 for the host. This only shows that the call runs; the real count needs a client (LocalRun).
- U3-23: `DrnWiring.RequestStatus()`, then read `DrnWiring.Allowed`, `Limit` and `Used`.

## Buttons to click (through their handlers)
- Physics options: Revert (Apply writes settings, so leave it for the local run).
- Tool shortcuts: open the picker, pick a tool, close.

## Not seen here (needs a second player, a dedicated server or real keys)
- Real host refusals for NotYours, CityProperty, MaterialNotAllowed, Lockdown, TooLarge, NoFunds, PropLimit and WireLimit, because the editor host is never refused. They're in LocalRun rows 15–18, 63a, 92 and 93, and the Protection rows QA v2 adds.
- The tool gun or physgun on a granted prop (H2-04, D-39, D-55, R-70), dupe copy refused (U6-29), carry refused, and builder access with another player listed.
- Physics options Apply, read-only and typing: they need focus or real keys, so the user does them.
