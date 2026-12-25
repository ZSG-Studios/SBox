# Two-player scripted runs

Once per release; after a failure rerun only that scenario (`-Only`). A private dedicated server and two game clients on one PC, on the local master build, with every step driven by script.

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1
```

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only join,money -Keep
```

- **Before:** close the editor (two clients and a server need the memory). The run takes `%TEMP%/drn-build.lock`.
- **Disk:** everything goes under `.data_drn/`: one copy of the game in `runs/multiplayer/stage`, deleted when the run ends (kept with `-Keep` until the next run). The engine writes the run's test saves under its own `data/local/<run>`; they are moved into the results at the end.
- **Memory:** `Run.ps1` starts clients in real 1280x720 windows with small textures, collects the .NET heap earlier (server and clients log `GC Satori (... Gen2Target 120)`), and lets the server and A settle and page out before B starts. B is started only when needed and closed when no later scenario uses it (not with `-Keep`), so a run of `loadouts,release` needs one client. `config` uses both: it reconnects them after its restart. `-Full` turns off the settings and the paging, not the B rule (use it for screenshots). Measured 22 December without them: server 3.9 GB, clients 4.2 and 4.6 GB. `Run-Input.ps1` is unchanged.
- **Memory limit:** with under 11 GB free (or `-CapGB n`) Windows keeps the server and clients within 7.5 GB of physical memory between them (26% server, 37% each client); the rest is paged out. Nothing is removed from the game, but it runs slower, so a timeout under the limit is worth one rerun without it. Every run writes `memory.csv` and a memory table in `results.md`.
- **Safety:** every server and client window is shown on your desktop without taking focus, the clients side by side. Do not click into them during a run, which would hand them your keyboard and mouse. A server window stays blank, its output goes to files. The lobby is private and the password is new each run. Only processes the run started are closed. Under 0.8 GB free, the client being started is closed.
- **Data:** a fresh project name each run, so saved data goes to `data/local/<run>` in the master engine folder. It is moved into the results when the run ends. Live data is not touched.
- **Results:** `.data_drn/runs/multiplayer/results/results.md` (replaced by the next run; each run's `results.md` is also kept in `runs/multiplayer/history/`): PASS, FAIL, or SEE (a person must look or press a real key), each with Status.md row ids. Server log beside it.
- **Scripted requests are not real input.** A PASS shows the server and both clients agree; it does not show that a key or button works.

| Scenario | What it does |
|---|---|
| join | Both see each other, default loadout, reconnect keeps hotbar, items, money and job, respawn |
| money | Payment with a repeated confirmation, ATM withdrawal, hand over cash, death drop, one pickup |
| property | Buy a door, lock, grant and revoke access while both are online |
| party | Create, invite, accept, permissions, `/p` chat, leave |
| comms | Private message, block, whisper range |
| building | Refused tools, a permitted tool, the prop limit, undo |
| jobs | Two players race for the one courier seat |
| cleanup | Whole-map cleanup keeps the city on server and clients |
| business | Hire, duty, NPC clerk leaves and returns, fire |
| protection | B cannot remove A's prop |
| sharing | A grants and withdraws each prop right (player, friends, party); B tries the physgun, tools, collisions, delete and copy |
| doors | A garage button, same state for both |
| weather | Same weather for both and for a late joiner |
| restart | Money, layout, party and owned door survive a server restart |
| courier | A courier run with its own pay and no double hand-in |
| store | Two players buy at the same moment, the treasury takings, a staff offer |
| election, police, medical | Mayor election, lockdown, warrants; duty, custody, release; an EMS call and revive |
| mail, world | A letter and a board notice; NPCs shrug off damage, a city event |
| building, party-doors | The prop burst limit; the party Doors permission |
| config | A second server refused the data folder, the hotbar record, the Jobs module switched off |
| windows, windows-restart, glass | Fitted and broken panes, both players and a late joiner, repair, and after a restart |
| custody, fines, wages, stock, shop-props | Arrest and release, police and taxi money, unpaid wages, offers and restocks, staff building in a shop |
| uniform | A required job uniform refuses other colours; off duty the colour can change |
| item-manage, reports, logs | Protect and discard, a player report, the admin log files and a refused log search |
| medical, ambulance, government | NPC and player care, the station ambulance, the city budget and permits |
| property-sale, property-race, shop-building, door-gates, vehicles, disabled-vehicles | Sales, two buyers at once, shops that follow their building, job doors, owned and switched-off cars |
| guest-pass | Guest passes on a map car (adds the car to the test copy; needs the CanalGarage buggy definition compiled once) |
| equipment | Armour worn, damaged, changed and kept over a reconnect, with two test vests registered for the run |
| items, loadouts, afk-release | Drops and a reconnect during a purchase, job weapons, the seat freed from an idle player |
| crash, upgrade, returning, staffdata, performance, release, integrity | Kill and recover, a data format upgrade, a returning player, staff data, the perf probe, release checks, the saved-data check |
| journeys (`Run-Input.ps1`, after keys and staff) | New player and builder journeys, scoreboard, object card text, stock screens gone |
| not-scripted | Lists every other asked row with why it is not proven: real keys, staff account, release work, or no script yet |

## Faster reruns

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Keep
```

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Failed -Reuse
```

- **-Failed** runs only the scenarios that did not pass when they last ran (`runs/multiplayer/status.json`, one entry per scenario, kept between runs; a run that stops early leaves the rest as not run). `-Plan` lists them and starts nothing.
- **-Keep / -Reuse** keeps the copy, the server and the clients. `-Reuse` takes them over, and starts afresh if they are gone or anything under `Assets`, `Code`, `Localization` or `ProjectSettings` is newer than the copy. A later run without `-Reuse` closes them first. After `-Keep` or `-Reuse` the build lock is free, but the processes still hold memory.
- **Each scenario stands alone.** Before it, both players are put in the city, alive, free and Citizen, with money, no emergency, and the run's own settings. A `# Setup:` header names what else it needs (`mayor`, `police`, `flat`, `party`, `store`, `mail`, `nooffice`; see `State.ps1`), and the runner makes it so.
- **One failure, not a chain.** A setup that cannot be made is one FAIL, and the scenarios that need it are SKIP (tried once more, then no longer). `Require` does the same inside a scenario. A server or client that exits is started again (at most twice a run).
- **Writing a scenario:** wait for state (`Wait-Ask`, `Expect-Soon`) rather than sleeping. `Expect-Soon` only where the expected answer cannot be true before the action; "nothing happened" checks still need a pause or a reply to wait for. Never assign a variable named `$run...` or `$Mp`: the scenario shares the runner's scope (`Test-Offline.ps1` checks).
- Seconds per scenario are in `times.csv` beside `results.md`.
A bad connection: `Run.ps1 -Lag 150 -Loss 2 -Only money,property,party,business,items,restart,join,weather`. The lag is added to what the server and each client send, so a round trip gains twice the figure; loss drops unreliable messages only.

**Status:** first run 22 December; the fixes since have only partly been rerun. `Probe.cs` returns `ERR: ...` for a wrong name and explains the expression form.

Offline check (no s&box program starts; it takes the newest client build under `.data_drn`, or pass `-GameDll`):

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Test-Offline.ps1
```

## Screenshots

Every PASS, FAIL and SEE line saves a picture of each running client to `.data_drn/runs/multiplayer/results/shots`, named `number_rows_status_scenario_client.jpg`. The window's picture is asked of Windows without activating it; if that gives nothing, the client renders one (`screenshot_highres`; never `screenshot`, which writes to the Steam screenshot library).
