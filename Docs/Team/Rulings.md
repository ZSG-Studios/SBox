# Coordinator rulings

Calls the Coordinator made where the plans left a question open. User decisions live in `CLAUDE.md` and override these.

| Date | Question | Ruling |
|---|---|---|
| 2026-12-18 | Sandbox components in `Assets/scenes/drn_system.scene` (`SpawnMenuHost`, `UI.Notices`, `HudLayer`, `DragHandler`) | Plain infrastructure that draws nothing a player can see may stay: `HudLayer` as a panel host, and `DragHandler` if our drag and drop uses it. Anything that can show Sandbox UI goes, under "Only DarkRP Next UI": `UI.Notices` is replaced by our notifications, and `SpawnMenuHost` stays only if it is the host our own Q menu mounts into and never shows Sandbox's menu. Client UI v2 checks each one and removes or replaces it. |
| 2026-12-18 | Engine keys (Q, C, Tab, E, 1–0, driving) read-only in Settings · Controls | Not enough. The user's decision lists the menu, Q/C menus, scoreboard, hotbar slots, Use and driving by name. Each must be rebindable through `DrnControls` from our side, with Sandbox unedited. If one truly can't be, Settings v2 says which and why. |
| 2026-12-18 | Controller support | Out of scope for now: keyboard and mouse only. Nothing may break if a controller is present. Revisit only if the user asks. |
| 2026-12-18 | Spectator, free cam, staff diagnostics overlays, staff administration (UI-Plan §31) | Staff administration is in scope (audit, permissions and groups, spectate, server settings, map management) and goes to a Staff Admin role. Free cam and diagnostics overlays are staff-only tools inside that role, never reachable by players. |
| 2026-12-18 | Activities, emotes, AFK and inactivity warnings, timed events, prize draws (UI-Plan §28) | In scope; goes to an Activities role. |
| 2026-12-18 | Backup, rollback, install verification, performance measurements | In scope; goes to an Ops role, with Server's help for persistence hooks and QA's for measurement tooling. |
| 2026-12-18 | Inventory Favorites (UI-Plan §10) | Deferred, not cut: the server keeps no favourite flag yet. Server v2 adds a persisted per-item favourite after its current queue; UI Inventory then adds the filter. |
| 2026-12-18 | Character preview on the Inventory page (UI-Plan §11) | Left out: the Character page's `DrnAppearanceCard` is the one preview; Inventory doesn't duplicate it. |
| 2026-12-18 | "Editor compile is red" from roles' in-progress files | Not a queue blocker: editor turns run a snapshot of committed HEAD (`Tools/EditorSnapshot.ps1`). Only a compile error in a commit blocks the queue; report those to their owner and the Coordinator. |
| 2026-12-18 | `Sandbox.UI.Notices` in `drn_system.scene` (follow-up) | Kept as the hidden message source: `DrnNotices` draws every notice and `DrnHudVeto` keeps Sandbox's panel hidden, while building refusals and other messages still arrive through `Notices.AddNotice`. Nothing of Sandbox's shows, so it meets "Only DarkRP Next UI". `DragHandler` is removed (23c4bb4). |
| 2026-12-18 | Job uniform enforcement (UI-Plan §29 "job uniform restrictions") | In scope as an optional per-job `UniformRequired` setting, off by default. When on, the server applies the job's uniform on duty and refuses other outfits while on duty, with a short reason. Server v2 owns it, after its current queue; the Character page shows the lock. |

## Transfer history cost (Coordinator, 2026-12-18)
Ops' proposal `Docs/Operations/Proposals/TransferHistoryCost.md` (c0a8eb5) is accepted if Server v2 takes it up. An on-disk edit of old journal rows while the server runs may be caught by the rolling verifier a few seconds later rather than at the next payment. That's acceptable because such edits are outside the game (only someone with disk access) and the check still fails closed. Server v2 decides whether to build it.
