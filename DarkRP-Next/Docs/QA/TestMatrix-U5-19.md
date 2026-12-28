# U5-19: test matrix for Scoreboard and Moderation (UI-Plan §38)

2026-12-23. Suites run on the working tree that day: UiHud 305, Client 4849, ReportQueue 35, StaffRows 39, StaffGaps 44,
StaffView 29, StaffAdmin 131 passed. `StaffApp` (new, another chat's) did not compile: its stand-in `AddText` is an
instance method, the game's is static. The two-player and editor steps below were not run.

| Area | Scenario | Offline proof | Live step | Left unproven live |
|---|---|---|---|---|
| Scoreboard | Hold, release | UiHud (Tab unpinned) | `Input/keys.ps1` U3-39, `ui-hud.sh` U3-39 | physical key |
| Scoreboard | Toggle | UiHud (click pins, Tab closes pinned) | same (O) | none |
| Scoreboard | Sorting | UiHud (reverse, ping within job, selection kept) | `Input/staff.ps1` U3-38 picture | judge the picture |
| Scoreboard | Duplicate names | UiHud (selection stays on the player past a namesake) | none | two accounts cannot share a name here |
| Scoreboard | Reconnect | UiHud (old row does not select a rejoined player) | `Input/keys.ps1` last block (added, never run) | until it runs |
| Moderation | Submission | Client (ReportChecks), ReportQueue | `Input/staff.ps1` U5-31 | real staff account |
| Moderation | Replacement | Client (replaced draft and delayed send), ReportQueue (duplicate refused) | none | second report over an open one, live |
| Moderation | Staff scope | StaffRows, StaffGaps, StaffView, StaffAdmin (ranks) | `Input/staff.ps1` U1-42, U5-19 | real staff account |
| Moderation | Late response | Client (stale and duplicate replies ignored) | none | offline only: a live run cannot delay one reply |
| Moderation | Resolution | ReportQueue | `Input/staff.ps1` U5-31, `staff-app.sh` queue-resolved | real staff account |

**Can U5-19 close?** Not yet: run `Run-Input.ps1 -Only keys,staff` and judge its pictures. A real Steam staff account
stays with the user.
