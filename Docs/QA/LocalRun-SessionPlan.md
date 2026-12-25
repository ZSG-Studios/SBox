# Shortest session plan for the hand and two-client rows (23 December)

Row numbers are [LocalRun-Checklist.md](LocalRun-Checklist.md) rows: read the row for the exact expected result, and record the result there. "Tracker" lists only rows still open in [Status.md](../Team/Status.md) that the step is the live part of. A row closes only if its own note asks for nothing else (a script, a patch or shots).

## Before the person sits down (once per release, no person)
1. Run the scripted two-player scenarios (`Tools/Multiplayer`, `Run-Input`) and the editor shot steps. They cover the rows [LocalLane.md](LocalLane.md) marks Scripted, so none of those are repeated below.
2. **Do not run a step before every patch in its "Wait for held patches" column is applied**, or the result describes screens and behaviour that are about to change. Names are the files in `.data_drn/tmp/test-memory/working-order.txt`, applied in that order; `git apply --reverse --check --ignore-whitespace <patch>` succeeding means it is in (a patch a later one builds on may stop checking that way, so MAIN's apply log settles a doubt). On 23 December none of them was in.
3. Start a dedicated server with fresh data, client A, and client B where a session needs it (one PC: `-joinlocal`; the person swaps windows).

Do the sessions in order. Each reuses what the one before left open.

## Session 1: one client, real keys and mouse

| Order | Open and press | Rows | Tracker | Wait for held patches |
| --- | --- | --- | --- | --- |
| 1 | Start the client fresh at 1280×720, 1024×768, 2560×1080. Hold Q and Tab while joining. Fail one join, then join and press Cancel once. Watch the intro. | 35, 10, 37 (intro half) | U5-18, U5-51, U6-42 | wording-3, u4-46-small-screens |
| 2 | Press M, then run `bind f4 rp_help` and press F4. Press Tab (hold), N. Wait 10 s unspawned. | 23, 8, 7, 9 | U5-18, U5-08, U6-18, U6-33, U6-34 | scoreboard-fixed |
| 3 | M, open a sheet or picker, press Escape until closed, move the mouse. Then open chat and type the menu key. | 55 | U5-18, U1-39 | u1-36-input-priority |
| 4 | Sprint with Shift, jump with Space until stamina is empty, stand still. Eat from the inventory and from a hotbar key. Let food run out. | 5, 6, 60, 61 | U5-39 | — |
| 5 | Alt+1, 2, 3; walk holding Alt; Alt while placing with the tool gun. Holster, then Re-equip Last with Keys out. Middle-click with the tool gun. | 54, plus R-63 and U1-35 (no row) | U5-44, U1-36, R-63, U1-35, U5-39 | u1-36-input-priority, hotbar-last |
| 6 | Inventory: drag item → slot → grid → hotbar → cell → off; hold at the page edge; drop onto a slot the host refuses. | 13, 41 | U5-20, U6-24 | wording-3, u4-46-small-screens, inventory-limits, inventory-capacity, tile-focus |
| 7 | Wheel to the end of: Inventory, Shop, roster, Settings · Appearance, City laws and Notices (at 1024×768), Garage, Home, Q lists. | 14, 44, 45 | U1-29 (with its rows8 shots) | polish-home, polish-shop, scoreboard-fixed, city-layout, four-pages, width-3-noparty-nohelp, wording-3, u1-29-reduced-motion |
| 8 | Q: hold and toggle, set toggle and reconnect; C the same. C on a prop and click its pips. Rope two props with the tool gun, then undo. | 43, 11, 63c, 130 | U3-27, U5-08, U5-26 | flat-props, q-props-on-daybreak, sandbox-theme, card-guide-redesign, tool-reticle, u1-36-input-priority |
| 9 | Settings: rebind the menu key and one slot key; tap Alt, Shift, Ctrl into Walk, Sprint, Crouch; change scale, theme, crosshair; Apply, quit, rejoin. | 56, 56a, 57 | U1-31 (Apply kept after rejoin) | hotbar-last, u1-29-reduced-motion |
| 10 | High contrast and 130%, return to startup, join again. | 36 | U5-18, U6-42 | — |
| 11 | Set the game language to French, restart, walk every M page, the store screen, the ballot, one refusal. Set English again. | 140 | U4-45 | every page patch in the file: run this step last |

Note: row 43 still mentions dupes, which are retired; skip that part.

## Session 2: two clients, building by hand (person plays A, B stands or presses)

| Order | Open and press | Rows | Tracker | Wait for held patches |
| --- | --- | --- | --- | --- |
| 1 | Spawn a crate on B; physgun near, drop, freeze around B; throw; push; ride; stand on your own held prop; fling hard. | 15, 16, 26–32 | none open (D-44 is closed; live proof) | — |
| 2 | Repeat the throw with `BlockPropDamage` 0 then 1; push a crate into a clerk, counter and shelf. | 34, 34a, 34c | none open | — |
| 3 | B holds C on A's crate, drags it, tries a tool; B pastes, bursts, removes; A grants access; B removes again; revoke. | 17, 18, 128, 129, 91 | U1-12, U5-12, R-70, U3-15, U3-21, U3-22 | card-guide-redesign, owner-label |
| 4 | B hits A once. Police B cuffs and batons A. | 12, 114, 115 | U5-13 | — |
| 5 | A tries tools on a map prop, counter, shelf, ATM and NPC; B's prop too. | 62, 63a | none open | — |

## Session 3: two clients, Use and doors

| Order | Open and press | Rows | Tracker | Wait for held patches |
| --- | --- | --- | --- | --- |
| 1 | Buy a door, lock, unlock; give B access, B opens its prompt, revoke. Look at your own, B's, locked and for-sale doors. | 21, 84, 85, 105, 107 | U5-30, U6-45, U3-46, U4-12 | official-doors, manholes-on-official-doors, owner-label |
| 2 | ATM with Use: deposit, withdraw, walk away with it open; both press Use on dropped cash at once; drop key; Use on B's drop. | 48, 49, 52, 101, 106 | none open | atm-screen, atm-activity-tab, inventory-limits |
| 3 | Store counter with Use; car seat with a driver pass. | 64, 87, 131 | none open | gameplay-storescreen, storesave, roof |

## Session 4: two clients, driving

| Order | Open and press | Rows | Tracker | Wait for held patches |
| --- | --- | --- | --- | --- |
| 1 | Drive own and borrowed car with B as passenger; ram B and a clerk; push a driverless car. Use a map door, button and lift. | 20, 33, 34b | U4-16, U3-51, U3-34, U3-35 | official-doors, manholes-on-official-doors, owner-label |
| 2 | Taxi fare, repair, courier parcel, shipment handover, company van. | 81, 82, 83, 86, 134, 137, 138 | H1-11 | b36-console-route, b36-parcel-progress |

## Session 5: staff (needs a real staff account for S, and client B)

| Order | Open and press | Rows | Tracker | Wait for held patches |
| --- | --- | --- | --- | --- |
| 1 | Tab and O, pick B: mute, B talks, unmute. Nameplate near, behind a wall, far, in a party. | 94, 95, 96 | U3-37, U3-38, U3-50, R-59 | scoreboard-fixed, party-revamp, gameplay-partyinvite, spectate |
| 2 | Warn, staff mute, kick, ban and lift from the roster, right-click and Reports. | 97 | U4-32, U5-19, U5-50, U6-41 | scoreboard-fixed, spectate |
| 3 | B reports S; S claims and asks; B answers; S handles; repeat with S offline. Grant and revoke B's staff view. | 98, 99 | U4-31, U1-42, U5-31, U6-41 | staff-logs-ui, u515-staff, four-pages, width-3-noparty-nohelp |
| 4 | S makes A a business owner; S lists businesses; S does the city-property actions. | 132, 122, 63 | B-15 | roof |

Without a staff account, skip Session 5; nothing else depends on it.

## Not in this plan
- Rows marked Scripted in LocalLane.md: MAIN's scripted runs.
- Tracker rows blocked on PowerShell 7, publishing or an upstream update (H1-04, U4-37, U5-23, U6-02, U6-14, R-65).
- Rows waiting on a patch, a shot verdict or a ruling rather than a person.
