# DarkRP Next · Master plan

This is the single plan for finishing the whole DarkRP Next framework. It joins every source of scope into one list. The row-by-row tracker is [Team/Status.md](Team/Status.md): every requirement below has a row there with an owner, a state and evidence. Owner: Coordinator. Last rebuilt 2026-12-18, while all work was paused for the audit.

## 1. Scope: what "100% complete" means

Every requirement from these sources, nothing dropped:

| # | Source | What it covers |
|---|---|---|
| S1 | [Plan.md](Plan.md) | Engineering plan:<br>• delivery order 1–5<br>• boundaries and hosting<br>• the 13-area coverage table with acceptance scenarios<br>• prop protection<br>• operator configuration and the developer API<br>• Workshop addons<br>• 64-player qualification<br>• updates and rollback<br>• standalone export (separate milestone) |
| S2 | [UI-Plan.md](UI-Plan.md) | Player interface §1–40, Phases 0–12, final acceptance and the implementation and acceptance register |
| S3 | [Business-Plan.md](Business-Plan.md) | Businesses, stores with NPC fallback, Medical, Services, Government, city treasury and elected budget, real-world points of interest |
| S4 | [CLAUDE.md](../CLAUDE.md) "User decisions" | Every decision bullet the user has made, including:<br>• menu key, hotbar, item tiles, selection, Inventory and Equipment as one page<br>• only DarkRP Next UI, Sandbox unedited plus patch hooks<br>• food, water and stamina; crosshair; prop safety<br>• starting loadout, dropping items, bank and ATMs<br>• businesses, rebindable keys<br>• DXRP reference, parties and persistent permissions |
| S5 | Role scopes added later | • [Parties.md](Parties.md)<br>• Communication (UI-Plan §27 gap list)<br>• Staff Admin (§31), Activities (§28)<br>• [Operations](Operations/README.md)<br>• Platform & Release<br>• Sandbox patch hooks ([Team/SandboxUpdate.md](Team/SandboxUpdate.md))<br>• DXRP windows and doors ([Downtown/DXRP-Openings.md](Downtown/DXRP-Openings.md)) |

A requirement counts as **done** only when it has been seen working, with named evidence: a screenshot, a test that runs it, or a local-run row. "Code on main" is not done.

## 2. States (used in Status.md)

| State | Meaning |
|---|---|
| done | Seen working, with evidence linked |
| NV | Code on main, not seen yet |
| WIP | Partly built |
| missing | Nothing on main |
| blocked | Waiting on something named (map survey, a second player, a dedicated host) |
| decide | Needs the user |

## 3. Path to complete

Work runs in parallel by owner. These are the gates every row passes through, not a strict sequence.

1. **Build:** every missing and WIP row is built by its owner, with offline tests by QA. Owners never idle while waiting for the editor; they build the next row.
2. **Map data:** Downtown's survey places ATMs, store sites, the car lot, NPC posts, doctor and EMS posts, mailboxes and boards, and rebuilds windows and doors on the map's own frames, doors and glass. Downtown, Banking, Stores, Places, Medical, Services and Communication finish their rows on top.
3. **Seen in the editor:** the Screen Check runner shoots every UI row in batches from each role's `Docs/Team/screenchecks/<role>.md`. Roles fix what it reports, and it re-shoots. Gameplay checks that need the editor to iterate keep a slot in [Team/EditorQueue.md](Team/EditorQueue.md).
4. **Real keys, two players, dedicated server:** a Coordinator-run private local server plus clients covers [QA/LocalRun-Checklist.md](QA/LocalRun-Checklist.md). Every row that needs focus, real keys, a second player or a dedicated host is "blocked" until that run, never assumed.
5. **Platform and scale:**
   - Platform & Release: client artifact check, dedicated bundle, packaging dry run (nothing is published).
   - Ops: the 64-player load harness, plus an upgrade and rollback rehearsal.
   - Addons: the three proof addons.
6. **Final acceptance:** UI-Plan's final acceptance and Plan.md's coverage scenarios, all marked done with evidence. Standalone export stays a separate milestone and is reported separately.

## 4. Rules that keep the swarm working

- One owner per file and per row; the owner is the CLAUDE.md role table entry.
- Every session keeps building while waiting. The Release Audit sweep each hour hands idle sessions their next unfinished row.
- The Coordinator keeps the editor queue moving and replaces any session that stops answering.
- New user decisions go into CLAUDE.md first, then into Status.md as rows, the same day.
- Nothing is published, uploaded or released.

## 5. Progress

The current counts are at the top of [Team/Status.md](Team/Status.md). This file changes only when scope changes.
