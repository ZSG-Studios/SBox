# LocalRun rows on the local dedicated server: what the lane covers, and what the user plays

QA owns this file. It splits every row of [LocalRun-Checklist.md](LocalRun-Checklist.md) by who can run it on one PC with [Platform & Release's local multiplayer](../Release/LocalMultiplayer.md): a real `sbox-server` and `-joinlocal` clients.

**What the lane can do.** Clients are driven only with `sbox-cli --connect <pid>`: console commands, `run_csharp` and screenshots. They are never focused (CLAUDE.md), so no real key, mouse, wheel, drag or held button reaches them. `run_csharp` can call the same `GameManager` request a button calls, read state and move the local pawn. The server can be stopped and started again. Each `-Instance` index is its own fake Steam account, the same on rejoin, and none can be staff (CFG-198).

**What a lane run proves.** The server's answer and what the other client sees, not the key itself. A row counts as run only for the part its lane covers. The user plays the rest.

**Before any of it runs** (LocalMultiplayer.md, "Open items"):
- one complete compile on the snapshot, so `Start-LocalServer.ps1` stops refusing;
- the first client join seen;
- two clients at once seen;
- a third `-Instance` seen, for rows 68 and 90.

## Lanes

| Lane | Meaning |
|---|---|
| **Scripted** | The whole row runs in the lane: server plus clients through sbox-cli |
| **Split** | The server part runs in the lane; the part with a real key, mouse, Use or driving is for the user |
| **User** | Needs real keys, mouse, driving or physics by hand: the user plays it |
| **Out** | Needs staff (S), which lane accounts can't be |

Count: Scripted 55 · Split 35 · User 44 · Out 8 (of 142 rows).

| Row | Lane | How, or what stays for the user |
|---|---|---|
| 1 | Scripted | Start client A while the server is still loading (before `game.load success`); read the refusal from the client log or screenshot. |
| 2 | Scripted | Join; read the spawn position with run_csharp against the job's spawn point. |
| 3 | Scripted | A dies (damage from run_csharp on A's own pawn, or `kill` where the build has it), then respawns; screenshot the HUD, hotbar and vitals. |
| 4 | Scripted | Stop client A, start it again with the same `-Instance`; compare money, job and items. |
| 5 | User | Real Shift and Space. |
| 6 | Split | Eating from the inventory: the use request through run_csharp. From the hotbar: a real slot key. |
| 7 | User | Real N. |
| 8 | User | Real held Tab. |
| 9 | Scripted | Leave A unspawned 10 s; restart the server for the map change; screenshot for no stock "Tip —" notice. |
| 10 | User | Real held Q while joining. |
| 11 | User | Real held C, right-click and pips. |
| 43 | User | Real Q hold and toggle, two-click delete. |
| 12 | User | B must really fire at A. |
| 13 | User | Real mouse drag. |
| 41 | User | Real drag at the page edge. |
| 42 | Scripted | Give, Discard and Protect are server requests; send them through run_csharp; check B's inventory. |
| 14 | User | Real mouse wheel. |
| 15 | User | Physics gun by hand. |
| 16 | User | Physics gun by hand. |
| 17 | User | Tool gun and physics gun fired by hand. |
| 18 | User | Tool gun by hand. |
| 19 | Scripted | Give pass request; read both garage cards by screenshot. |
| 20 | Split | Borrow, spawn and Return all: requests. Driving: User. |
| 40 | Scripted | Park and Locate requests; screenshot the card. |
| 21 | Split | Buy, lock and unlock: requests, and B's view by screenshot. B trying to open the locked door with Use: User. |
| 22 | Split | The vote request and the result: scripted (the poll opens on its own; no staff needed). Opening the ballot with real keys: User. |
| 23 | User | Real M and F4. |
| 24 | User | Real button clicks (their handlers are already covered by Screen Check). |
| 25 | Scripted | Apply a permitted tint through the request on the dedicated host; screenshot B for the new look; a refused tint. |
| 26 | User | Physics placement by hand. |
| 27 | User | Physics gun by hand. |
| 28 | User | Throw or punt by hand. |
| 29 | User | Moving a prop by hand. |
| 30 | User | Physics gun by hand. |
| 31 | User | Physics gun by hand. |
| 32 | User | Physics gun by hand. |
| 33 | User | Driving. |
| 34 | User | Repeats row 28. |
| 34a | User | The physics gun, pushing and throwing by hand. |
| 34b | User | Driving. |
| 34c | User | The file and reload are host-side, but repeating 34a needs the physics gun by hand. |
| 35 | User | Real window sizes and a real Cancel click. |
| 36 | User | Return to startup and join again with real clicks. |
| 37 | Split | The vote and its close: scripted. Watching the intro first to last: User. |
| 38 | Scripted | CityGuide.TryOpenPaymentRecipient through run_csharp on B, then the $10 payment request; read both wallets. |
| 39 | Scripted | Select each product through the Shop page's handler; screenshot the restore line. |
| 44 | User | Real wheel scroll in a real 1024×768 window. |
| 45 | User | Real mouse wheel. |
| 46 | Scripted | Seed an old profile (Primary, Secondary, Melee) into the local server's data folder (`data/local/drnlocalmp`) before start; join, read Inventory, reconnect. |
| 47 | Scripted | Seed a one-balance profile; join, read cash and bank, reconnect. |
| 48 | Split | Deposit, withdraw and recent activity: requests. Opening the ATM with Use in range: User. |
| 49 | Split | Out of range and limit refusals: requests after a run_csharp teleport. Walking away with the screen open: User. |
| 50 | Scripted | Transfer requests; stop client A during the second transfer and start it again; read both banks. |
| 51 | Scripted | Give cash request next to B, then after a run_csharp teleport across the map. |
| 52 | Split | The cash drop on death: scripted. Both players pressing Use on it at once: User. |
| 53 | Scripted | Shop purchase request; read cash and bank. |
| 54 | User | Real Alt chords. |
| 55 | User | Real Escape and mouse. |
| 56 | User | Rebinding and pressing the new keys. |
| 57 | Scripted | Set scale, theme and crosshair through the settings API, quit and rejoin; screenshot before the menu opens. |
| 58 | Split | Equip armour and reconnect: scripted. Taking damage: from run_csharp, or User if that isn't allowed on the client. |
| 59 | Scripted | Hotbar layout requests; Stop and Start the server; rejoin and read all three bars. |
| 60 | User | Real sprint and jump. |
| 61 | Split | Short `SecondsPerPoint` file and `rp_needs_reload` (server side); food levels read by run_csharp. The slower walk, run and crouch: User. |
| 62 | User | Tool gun and physics gun fired by hand. |
| 63 | Out | Needs staff (S). Fake Steam IDs can't be staff (CFG-198). |
| 64 | Split | The NPC purchase and the +25% to the treasury: through the store screen's request. Opening the counter with Use: User. |
| 65 | Split | Found, hire, cut and duty: requests; a third client C buys instead of S. Selling at the counter by hand: User. |
| 66 | Scripted | B goes off duty by request; a buyer's request at 30 s and at 61 s. |
| 67 | Scripted | After row 68 elects A: the budget request, then the wage cycle; read the accounts. |
| 68 | Scripted | Three clients A, B and C (C in place of S); wait 180 s; rp_candidate and votes through console commands. |
| 69 | Scripted | Console commands on A; B's lines by screenshot or log. |
| 70 | Scripted | Console commands on B. |
| 71 | Scripted | The budget request on A; B's line. |
| 72 | Scripted | Console commands. |
| 73 | Scripted | B takes the police job by request; teleports with run_csharp for the distance cases; console commands. |
| 74 | Scripted | Console commands; walking or respawning out of the cell by teleport and respawn. |
| 75 | Scripted | Console commands. |
| 76 | Scripted | Stop and start client A during custody. |
| 77 | Scripted | Console commands with and without police on duty. |
| 78 | Scripted | Console commands. |
| 79 | Split | Permit state: commands. Buying at the gun store counter: the store request, or Use by hand. |
| 80 | Scripted | Stop and Start the server; read rp_gov and the permits file. |
| 81 | User | Driving. |
| 82 | Split | Repair request and NPC mechanic: requests. Bringing a damaged car: driving, User. |
| 83 | User | Driving to the recipient. |
| 84 | Split | Access list changes: requests. B's lock prompt opened with Use: User. |
| 85 | Split | The share and its expiry: requests. B's door action at the right moment: User. |
| 86 | Split | Job change and the next pay update: scripted. The delivery: driving, User. |
| 87 | Split | The pass and its expiry: requests. Sitting in the car: Use, User. |
| 88 | Scripted | Post, open in City · Notices through the page handler, withdraw, then B's linked action request. |
| 89 | Scripted | RequestProcessStation and RequestProcessStart through run_csharp; walk-away and death by teleport and damage; Stop and Start the server; B with the wrong job. |
| 90 | Scripted | Three clients; each line sent as a chat command; read every client's chat log. Needs a third `-Instance` (two clients are the tested limit so far). |
| 91 | User | Grants are requests, but the tool gun and physics gun are fired by hand. |
| 92 | Split | Grant, revoke and the host's link refusal: requests through run_csharp, read on both clients. Picking the two objects in the C card and pressing a port: User. |
| 93 | Scripted | Links through run_csharp on each client: `SignalSystem.GetOutputs( button )` and the thruster's matching input, then `SignalSystem.CreateLink( output, input )`, which raises the C card's host RPC; unlink with `SignalSystem.SetConnected( output, input, false )`; Used read from `DrnWiring.RequestStatus()`; the deletes by request; the settings file before a reload; refusal codes read from the client notice. |
| 94 | Out | Needs staff (S) and real keys (Tab, O, mouse, typing). |
| 95 | Out | Needs staff (S) and real voice. |
| 96 | Split | Teleports, the party join (requests) and plate visibility by screenshot; the voice and chat marks need B to really talk and type: User. |
| 97 | Out | Needs staff (S). |
| 98 | Out | Needs staff (S); B's side alone is requests. |
| 99 | Out | Needs staff (S). |
| 100 | Split | The police actions and the vote by request with four `-Instance` clients (not yet seen); opening the roster card with real keys: User. |
| 101 | Split | Job join, inventory Drop and the reload by request and host console; the drop key: User. |
| 102 | Split | Arrest, release, pickup and respawn by command and request; drawing from the hotbar: User. |
| 103 | Scripted | Job join and Apply by request; A's view by screenshot. |
| 104 | Scripted | Both Join requests sent from run_csharp in the same frame window. |
| 105 | Split | The revoke by request; B's door action with Use: User. |
| 106 | Split | Drops by request, the despawn wait, the rate limit; Use on the drop and the drop key: User. |
| 107 | Split | Party and permission by request; Use on the door: User. |
| 108 | Scripted | `rp_map` on the host console; bindings read from the host log. |
| 109 | Scripted | Server Stop and Start; state read by run_csharp. |
| 110 | Scripted | Stop client A during its loading screen and start it again; death by damage from run_csharp. |
| 111 | Scripted | Job change by request; client A stopped and started; B's roster by screenshot. |
| 112 | Split | B's commands by console; "a staff member doing the same" needs S (lane accounts can't be staff). |
| 113 | Scripted | The budget file and reload on the host; the purchase by request; treasury and receipt read by run_csharp. |
| 114 | User | Attack presses with the handcuffs. |
| 115 | User | Attack presses with the baton. |
| 116 | Scripted | Arrests by command with three clients; positions read by run_csharp. |
| 117 | Scripted | Warrant commands; banners, HUD card and scoreboard mark by screenshot; the audit log read on the host. |
| 118 | Scripted | Arrest, then `kill` on A's console; position read by run_csharp. |
| 119 | Scripted | A moved by run_csharp; arrest, release and the timer by command; position and log read. |
| 120 | Scripted | Four clients; positions set by run_csharp (outdoors, indoors); bank read on the host. |
| 121 | Split | Lockdown and the prop spawn by command; trying a city door with Use: User. |
| 122 | Out | Needs staff (S) for the business list; the Mayor half is Scripted. |
| 123 | Scripted | After rows 73 and 77; treasury and budget lines read on the host. |
| 124 | Scripted | Commands on A; banners by screenshot on B; the vote from row 100. |
| 125 | Split | Placing, the Undo list and Clean up by request; the Z press: User. |
| 126 | Scripted | The limit on the host console; placements by request; the lock line by screenshot. |
| 127 | Scripted | Building off on the host while Q · Props is open (DrnMenu setup); refusals and the lock line by screenshot. |
| 128 | Split | The refused drag, physgun and tool by request; holding C and dragging: User. |
| 129 | Split | Spawn, paste, burst and the remover by request and console; the remover's attack press: User. |
| 130 | User | Real Q key, hold and toggle. |
| 131 | Split | The host log and the store screens by request; Use on the counter: User. |
| 132 | Out | Needs staff (S) to set the owner; the walk-out and grace are Scripted once A owns it. |
| 133 | Scripted | Restock and trade by command; positions set by run_csharp; the purchase by request. |
| 134 | Split | Restock, restart and config by host; delivery needs driving and Use: User. |
| 135 | Scripted | run_csharp on the host; shelves by request (staff part: Out). |
| 136 | Scripted | Config files and reload on the host; lists read by request. |
| 137 | User | Driving and Hand over at the counter door; the charges and restart are host-side. |
| 138 | Split | Seat entry and the post by run_csharp; driving: User. |
| 139 | Split | Posts read by run_csharp and screenshot; walking the parcel route: User; `rp_services_place` needs S: Out. |

## For the user to play

These need the user's own hands, on a local server and client started for them.
- **Whole rows:** see the "User" rows above.
- **Key parts of Split rows:**
  - Use on an ATM, door, counter, station or car seat (48, 21, 64, 84, 87; wiring ports in the C card, 92);
  - the hotbar key (6);
  - opening the ballot (22);
  - watching the intro (37);
  - walking away with the ATM open (49);
  - pressing Use on dropped cash together (52);
  - the slower movement (61);
  - driving (20, 82, 86).

A run is recorded in LocalRun-Checklist.md's Result column with the commit, the time and the clients, as before.
