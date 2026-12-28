# U1-09: retired screens, their replacements and the proof

2026-12-23. "Legacy UI is retired only after its replacement is verified."

**Proof columns.** Offline = a suite that builds or reads the replacement (stand-ins, nothing drawn). Seen = the state
recorded in `Docs/QA/UI-Matrix.md` (S seen, N not seen), taken from its rows, not re-checked here.
`ServerTests/RetiredScreens` keeps every project screen below deleted and its replacement declared and used.

## Sandbox's own HUD (in our scene `drn_system.scene`; guarded by `ServerTests/HudChildren`)

| Retired | Replacement | Offline | Seen | Verdict |
|---|---|---|---|---|
| Inventory bar | DrnWeaponBar | HotbarSwitch, UiHud | S (bar, weapon art) | verified (previous weapon by real key N) |
| Scoreboard | DrnScoreboard | Client | S | verified; second player N |
| Vitals | DrnPlayerHud | HudSettings | S | verified |
| Notices look (service kept) | DrnNotices | HudHelp, HudPicks | S (most states) | verified |
| Use prompt (PressableHud) | DrnUsePrompt | HudChildren | S | verified; 130% and themes N |
| Builder radial menu | DrnBuilderWheel | HudChildren | S (open with tools) | verified; hold and release by real key N |
| Tool info | DrnToolGuide | HudChildren | not in the HUD rows | **not proven here** |
| Cloud load ring | DrnCloudActivity | HudChildren | not in the HUD rows | **not proven here** |
| Kill feed | DrnEliminations | HudChildren | every state N | **retired before verified** |
| Owner labels | DrnOwnerLabel (a held patch removes it) | BuildOwnerRows | N | **retired before verified**, or removed by ruling |
| Drag handler | none (removed by ruling) | HudChildren | n/a | n/a |

The Sandbox Q and C menus are not retired: they are used, filtered (commit 41cb73c9).

## Project screens (old Codex and CityHelp UI, files deleted)

| Retired | Replacement | Offline | Seen | Verdict |
|---|---|---|---|---|
| CityHelp menu and topic bodies | DrnMenuShell and the rail pages | Client, Pages, PageShell | S (U5-16 done) | verified |
| GaragePanel | Garage page | GarageStale | S | verified; real borrowed pass N |
| PaymentForm | Payments page | Pages, PageShell | S | verified |
| JobPicker | Jobs page | PageJobs | S | verified |
| CityNotices window | City › Notices (`rp_notices` opens it) | PageCity | S | verified |
| CityReader | PrivateReplies | Client | **N** (expanded reader not seen) | **retired before verified** |
| ReportDesk, DrnPlayerDirectory | Reports page | Client, U3Rows | S (loading, retry) | partly; staff queue needs a staff account |
| DrnShortcutGuide | Settings · Controls, Help › Keys | Settings | Controls re-shoot N in part | partly |
| DrnFirstSteps | Help › First steps card | PageHome | S | verified |
| Old Loadouts views (5 files) | Inventory page | InventoryJourney | S | verified |
| DrnHudOptions | Settings · HUD | HudSettings | S at 16:9 | verified at one size |
| DrnAim | DrnCrosshair | Crosshair | dot, reticle and none S | verified |
| DrnTile, DrnStatCard | DrnItemTile, DrnStat | TileStates, SlotStates | S (tiles) | verified |
| DrnAlerts, DrnCameraStatus, DrnActionFooter, 19 unmounted Build panels | none: never reachable | RetiredScreens (first three) | n/a | n/a |

## Can U1-09 close?

No. Seen proof is missing for: kill feed (needs two players), expanded private reply reader, tool info,
cloud load ring, owner labels and the staff report queue. The release half ("release only
after acceptance") stays open with `Docs/QA/Acceptance.template.json`.

## Shot steps for what was not seen (none run yet)

| Replacement | Step | Picture |
|---|---|---|
| Kill feed | `ui-hud.sh` U3-45 (dev sample kills) | U3-45_feed |
| Expanded private reply reader | `unseen-replacements.sh` (14 replies); `u5-08-keys.sh` (one) | replies-many, u5-08-replies |
| Tool info | `unseen-replacements.sh` | tool-info |
| Cloud load ring | `unseen-replacements.sh` (held by a local timer, no download) | cloud-ring |
| Owner labels | `owner-label.sh`; none needed if the held patch removes the label | |
| Staff report queue | `staff-app.sh` (dev sample reports, not a real staff account) | U4-32 queue, queue-case |

All are one-player dev-session pictures: two players and a real staff account stay unproven. Reply filters are not stepped.
