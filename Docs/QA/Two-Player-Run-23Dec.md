# Two-player run for MAIN, 23 December

Run once per release. Every two-player script changed today, in one `Run.ps1` pass and one `Run-Input.ps1` pass. **Nothing below has run
since the changes**: scripts are parse-checked only. A PASS counts only after its screenshot is judged, and a row
closes only when every clause of it is covered; many scripts cover part of a row.

## Before the run

Only one held patch is needed:

| Patch in `.data_drn/tmp/` | Without it |
|---|---|
| `gameplay-partyinvite.patch` | `40-party`'s invite notice check (`D-51`, `D-52`) fails |

**Expected to fail, with no patch to fix it:** `40-party`'s three HUD party card checks for job, health and armour,
and distance (`R-59`). The HUD card shows names only; `party-revamp` adds those to the Party page, not the card.

`89-tenancy` skips itself until Doors' room rentals are applied. For screenshots of the final screens, apply these
first if you mean to keep them: `staff-logs-ui`, `scoreboard-fixed`, `wording-3`, `four-pages`, `party-revamp`,
`platform/startup-polish`. Patch notes per script: `.data_drn/tmp/fast-mp/patches-and-rows.md`.

**Order:** apply patches in the order of `.data_drn/tmp/test-memory/working-order.txt`; several only apply on top of
earlier ones. The two `serverdata/b36-*` patches are on hold and no pass needs them. Applied in that order to a copy
of the tree, the rest stack cleanly except `qa/u1-08-commands.patch` (fails on `ServerTests/Contracts/Civic/Laws.cs`;
no pass needs it). `startup-polish` and `doors/u5-08-run-step.patch` are not in that order; no pass needs them.

## Pass 0: no game

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Test-Offline.ps1
```

## Pass 1: all scenarios (68)

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Full
```

Drop `-Full` if memory is short (800x450, slower; `97-performance` figures then do not count). After fixes,
`-Failed` reruns only what did not pass. One pass is used because almost every scenario changed today.

## Pass 2: keys, mouse and staff

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run-Input.ps1 -Only onboarding,startup,keys,walk,priority,toolwheel,hud,windows,staff,journeys,staff-actions
```

`staff-actions` stays last (it restarts the map). `onboarding` and `startup` go first so they meet a fresh client.

## Rows each pass gives evidence for

**Pass 1:** B-01 B-03 B-04 B-05 B-07 B-08 B-09 B-10 B-14 B-15 B-17 B-19 B-22 B-23 B-24 B-25 B-26 B-27 B-28 B-29 B-31 B-33 B-48 B-50 C-01 C-02 C-03 C-04 C-06 C-10 D-11 D-12 D-13 D-14 D-19 D-20 D-23 D-31 D-39 D-50 D-51 D-52 D-53 D-54 D-55 D-56 D-57 D-62 D-67 D-71 D-79 D-80 H1-01 H1-07 H1-08 H1-09 H1-11 H1-14 H1-17 H2-02 H2-03 H2-04 H2-06 H2-09 H2-14 L-01 L-05 P-06 P-07 P-08 P-09 P-10 P-11 P-13 P-14 P-15 P-16 P-18 P-19 P-21 P-22 P-25 P-27 P-30 P-34 P-40 P-41 P-42 R-02 R-06 R-40 R-43 R-46 R-47 R-49 R-50 R-56 R-58 R-59 R-62 R-66 R-67 R-70 R-71 R-72 R-78 U1-05 U1-06 U1-18 U1-31 U2-11 U2-33 U2-34 U3-05 U3-09 U3-14 U3-15 U3-30 U3-31 U3-38 U4-03 U4-06 U4-09 U4-11 U4-12 U4-16 U4-17 U4-20 U4-30 U4-31 U4-33 U4-39 U4-41 U4-43 U4-44 U5-09 U5-17 U5-20 U5-21 U5-22 U5-25 U5-28 U5-30 U5-46 U5-48 U5-49 U5-62 U5-63 U6-06 U6-28 U6-29 U6-31 U6-37 U6-40 U6-45 

**Pass 2:** D-01 H1-01 H1-19 R-06 R-63 U1-06 U1-09 U1-12 U1-15 U1-34 U1-35 U1-36 U1-42 U2-16 U2-26 U3-17 U3-21 U3-24 U3-27 U3-37 U3-38 U3-39 U3-40 U3-55 U4-31 U4-32 U4-35 U5-08 U5-18 U5-19 U5-24 U5-26 U5-29 U5-31 U5-44 U5-50 U5-58 U6-19 U6-22 U6-23 U6-33 U6-41 U6-43 

Which script covers a row is in its `# Rows:` header or its check lines.

## Check these verdicts first (changed today to stop false passes)

| Script | Rows | What it now requires |
|---|---|---|
| `90-restart` | `U5-09`, `U5-20`, `U5-46` | the server's saved layout is unchanged across the restart |
| `44-medical`, `69-medical` | `B-23` | the revive happens at the body, not an automatic respawn |
| `63-loadouts` | `R-71` | the job's gun is in hand when the drop is refused |
| `92-crash` | `H1-11`, `U5-62` | the payment paid, and the kill landed during the stream |
| `43-police` | `R-47`, `R-49` | the stun and the warrant happened first |
| `45-government` | `B-31`, `B-48` | the treasury paid, not only the bank rose |

A kill that misses the stream in `92-crash` now fails: rerun that scenario alone.

## Freeze: run only the user's requests

For the list in `Docs/Team/User-Requests.md`, after MAIN's batch is in the tree. This replaces passes 1 and 2 above.
`Run.ps1 -Plan` lists 18 scenarios for the first command; nothing has run.

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only money,party,party-doors,sharing,mail,gameplay,windows,property,property-sale,property-access,tenancy,protection,building,shop-props,logs,reports,staffdata
```

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run-Input.ps1 -Only keys,toolwheel,staff,staff-actions
```

| Request | Where it is tested |
|---|---|
| 1 Payments page | `money` (the transfers); the page itself only in screenshots |
| 2 Party pages | `party`, `party-doors`, `sharing`; the page's job, health and distance only in screenshots |
| 3 Notifications | notice checks in `money`, `party`, `mail`, `gameplay`, `windows` |
| 4, 5 Props menu | `building`, `shop-props`, `keys`, `toolwheel`; flat layout and no vehicle props only in screenshots |
| 6 Doors and rooms | `tenancy` (needs `doors/rooms/rooms.patch`; never run), `property`, `property-sale`, `property-access` |
| 7 Remover | `protection`, `building`, `gameplay` |
| 8 Theme, 9 Manholes, 15 Full screen | screenshots only, no script check |
| 10 Official doors | `property`, `windows` |
| 12 Spectate | `staff-actions`; hearing the voice needs a person |
| 13 Bank activity tab | no tab check; screenshot only |
| 14 Admin logging | `logs`, `reports`, `staffdata`, `staff` |

Request 11 is done. A click step may miss where a request's patch changes a screen: judge the shot before calling it
a game fault.
