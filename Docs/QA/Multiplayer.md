# Two-player run on one PC

A private server and two game windows on this PC, on the local master build. Nothing is published. Allow about 90 minutes; run it once per release.

**Status, 2026-12-22:** MAIN has run a server and two clients on the master build three times, driven by script: joining, garages, windows, private doors, prop protection, store clerk, cleanup, restart, rain for a late joiner and keypads. Results and what was not tried are in the [run report](../Team/evidence/multiplayer/README.md). The hand steps below have not been run by a person.

**Run the scripts first.** [Tools/Multiplayer](../../Tools/Multiplayer/README.md) repeats most of the scripted checks and adds money, party, private messages, building limits and more. Those new scripts are written and not yet run against the game. Use the steps below for what needs eyes, ears or real keys.

## Run order for the scripts (MAIN)

No person needs to touch the game. One run at a time.

1. Close every editor. `Run.ps1` takes `%TEMP%/drn-build.lock` itself and stops if another run holds it. It also stops if port 46371 is in use (a server left by `-Keep` or a broken run).
2. Offline check, under a minute, starts no s&box program:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Test-Offline.ps1 -GameDll "$env:TEMP\drn-main\prereport\analyzer-client\bin\darkrp_next.dll"
```

3. A short run first, to prove the server and both clients start:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only join,money
```

4. Then everything. Scenarios run in file-number order; the restart, crash, upgrade and saved-data checks come last.

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1
```

5. Then the bad connection:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Lag 150 -Loss 2 -Only money,property,party,business,items,restart,join,weather
```

### If time is short: most open rows first

Each batch is its own run, so it can be stopped after any of them. Counted 23 December against `Status.md`: rows marked NV or WIP that a scenario in the batch checks by itself (rows that only get a SEE are not counted, and a row is counted once, in the first batch that has it). A passing check is evidence for a row; some rows also need a person.

1. **14 more rows** (B-29, R-47, B-26, R-49, R-78, U4-20, B-31, B-48, B-24, B-28, B-17, U4-09, B-05, P-11)

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only election,police,custody,government,fines,wages,stock,store
```

2. **12 more rows** (L-01, L-02, L-03, L-04, L-05, U4-31, U2-11, R-43, D-12, P-21, R-62, B-33)

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only logs,reports,item-manage,staffdata,items,mail,comms,world
```

3. **10 more rows** (D-03, U5-25, B-23, D-67, R-06, H1-11, P-15, B-19, D-79, U4-44)

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only join,medical,windows,panes,windows-restart,courier,building,shop-props,performance
```

4. **7 more rows** (H1-01, U1-05, U5-17, U6-06, U6-45, U5-62, H1-17)

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only release,crash,upgrade,integrity
```

5. **5 more rows** (P-13, U4-12, U5-30, U6-37, U5-22)

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only property-sale,property-race,shop-building,door-gates,vehicles,ambulance,glass
```

6. **2 more rows** (P-34, U5-20)

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only money,property,party,restart,config,returning
```

Read `results.md` in `.data_drn/runs/multiplayer/results/` after each; `memory.csv` beside it records each process after each scenario. The next run replaces that folder; `history/` keeps each run's `results.md`, memory table included.

**When memory is short.** Check free memory first:

```powershell
[math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB, 1)
```

| Free | What to run |
|---|---|
| 11 GB or more | Steps 3 to 5 as written. No limit is applied. |
| 8 to 11 GB | The same. The 7.5 GB limit turns on by itself and the run is slower. |
| Under 8 GB | Close the editor and check again. Failing that, try `-Only loadouts` (client B never starts), then `-Only join,money`. |

- [Tools/Ops/Run-DrnTwoPlayerLowMemory.ps1](../../Tools/Ops/Run-DrnTwoPlayerLowMemory.ps1) picks the limit from the free memory (down to 5 GB, needing about 6.2 GB free) and prints the command; `-Start` runs it. Limits under 7.5 GB are untried.
- Start with `-Only join,money` and read the memory table at the end of `results.md` before the full run.
- A timeout under the limit may only be slowness: rerun that scenario with `-Only <name> -CapGB 0` once memory is free.
- Compare performance figures (`-Only performance`) with budgets only from a `-Full` run.
- `-Keep` leaves client B open, so `config` can then hold more than the limit.
- A client is not started under 3 GB free, and one that is loading is closed under 0.8 GB. If B fails to start, only the scenarios that need it are recorded as failed; the rest still run.

**Needs a third player, which two clients cannot show:** a demotion vote that passes (P-19: the target cannot vote, so only one ballot is possible; `45-government` shows the refusals), a private message reaching nobody else (P-22, R-62), and a second prisoner sharing a cell (R-50, offline in ServerTests/ServerRows). A third client is not scripted: two already need the memory savings.

**Memory.** Measured 22 December with no savings: server 3.9 GB, clients 4.2 and 4.6 GB (12.7 GB). `Run.ps1` now saves memory by default, and with under 11 GB free it also holds the server and clients to 7.5 GB of physical memory between them (`-CapGB`), which is slower. Neither the savings nor the limit has been measured in a run yet.

**Expected peak with the limit on:** 7.5 GB of physical memory at most for the server (26%) and each client (37%), plus a few hundred MB for PowerShell and `sbox-cli`. It is a hard limit that Windows enforces from each process's start, so it holds while they load too; the second servers in `config` and `upgrade` get the server's share. It does not shrink what the game allocates: committed memory stays far higher (the two clients alone had 14.7 GB private on 22 December) and goes to the page file. The exception is `-Keep` with `config`, where B stays open beside the second server.

## The steps by hand

**Who does what**
- **MAIN** runs the PowerShell commands. They need no mouse or keyboard in the game.
- **Owner** plays both windows, one at a time. Every step marked **Owner** needs a person at the keyboard.

A is the first window and B is the second. Their accounts are fixed test accounts, not the owner's Steam account:

| Player | Account |
|---|---|
| A | `90071996842377217` |
| B | `90071996842377218` |

Each window picks a random name when it starts, so the name can change after a restart. The account is what must stay the same.

## 1. Set up

**Before starting**
1. **MAIN:** open the project in the master editor and let every resource compile, then close the editor. On 22 December 13 resources had never been compiled, including the new sky, door hinges, garage steel and four glass sounds. The server cannot compile them.
2. The two old Steam test servers were closed on 22 December, with the owner's approval. Close any editor too before starting the game windows.
3. Close other heavy programs. Stop if free memory falls below 4 GB.

**Load the commands.** Open one PowerShell window, paste this whole block, and keep the window open for the entire run. It starts nothing by itself.

```powershell
$repo   = "$HOME\Documents\S&Box\darkrp_next"
$engine = "$HOME\Documents\Codex\2026-12-21\gr\outputs\sbox\game"   # master build, never Steam
$port   = 46371
$run    = 'drnmp' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$stage  = "$repo\.data_drn\runs\multiplayer\manual\$run"
$game   = "$stage\$run.sbproj"
$data   = "$engine\data\local\$run\darkrp"
$key    = [guid]::NewGuid().ToString('N')
$procs  = @{}
$env:FACEPUNCH_ENGINE = $engine
# Windows must be visible and never take focus (CLAUDE.md), which Start-Process cannot do: use the harness's launchers.
# Dot-sourced first, so the functions below replace the harness's ones of the same name.
. "$repo\Tools\Multiplayer\Lib.ps1"
$Mp.Engine = $engine
$Mp.Stage  = $stage

function New-TestCopy {
    $null = New-Item -ItemType Directory -Force $stage
    foreach ($d in 'Assets', 'Code', 'Localization', 'ProjectSettings') {
        robocopy "$repo\$d" "$stage\$d" /E /MT:8 /XD obj bin .bin /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copy failed: $d" }
    }
    $utf8 = New-Object Text.UTF8Encoding $false
    $p = Get-Content -LiteralPath "$repo\darkrp_next.sbproj" -Raw -Encoding UTF8 | ConvertFrom-Json
    $p.Ident = $run
    [IO.File]::WriteAllText($game, ($p | ConvertTo-Json -Depth 20), $utf8)
    $lobby = "$stage\Code\Roleplay\Modules\Hosting\DrnHostLobby.cs"
    $old = 'DestroyWhenHostLeaves = true };'
    $text = [IO.File]::ReadAllText($lobby)
    if (!$text.Contains($old)) { throw 'The lobby line changed. Do not start a public server.' }
    [IO.File]::WriteAllText($lobby, $text.Replace($old, 'DestroyWhenHostLeaves = true, Privacy = Sandbox.Network.LobbyPrivacy.Private, Hidden = true };'), $utf8)
    . "$repo\Tools\Release\CompiledResources.ps1"
    $gaps = (Copy-CompiledResources "$repo\Assets" "$stage\Assets").Missing
    $stale = Get-ChildItem -LiteralPath "$stage\Assets" -Recurse -File -Filter '*_c' | Where-Object {
        $s = Get-Item -LiteralPath $_.FullName.Substring(0, $_.FullName.Length - 2) -ErrorAction SilentlyContinue
        $s -and $s.LastWriteTimeUtc -gt $_.LastWriteTimeUtc.AddSeconds(2) }
    "Copied to $stage"
    "Not compiled: $(@($gaps).Count)"; $gaps
    "Changed since compiled: $(@($stale).Count)"; $stale | ForEach-Object { $_.FullName.Substring($stage.Length + 8) }
}

function Send-Console([string]$who, [string]$command) {
    # \u0020 keeps Windows PowerShell from splitting the JSON at spaces.
    $json = (@{ command = $command } | ConvertTo-Json -Compress).Replace(' ', '\u0020').Replace('"', '\"')
    & "$engine\bin\managed\sbox-cli.exe" --connect $procs[$who].Id --call instance_console_command $json
}

function Get-JoinCount { @(Select-String -LiteralPath "$stage\server.out" -Pattern ' joined in ').Count }

function Wait-Join([int]$before, [int]$seconds) {
    for ($i = 0; $i -lt $seconds; $i += 2) { if ((Get-JoinCount) -gt $before) { return $true }; Start-Sleep 2 }
    return $false
}

function Start-TestServer {
    if (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue) { throw "Port $port is in use." }
    if (!(Test-Path "$data\settings.json")) {
        $null = New-Item -ItemType Directory -Force $data
        [IO.File]::WriteAllText("$data\settings.json", '{"StartingLoadout":["weapons/physgun/physgun.prefab","weapons/toolgun/toolgun.prefab","darkrp/property/downtown/keys.prefab","weapons/colt1911/colt1911.prefab"]}')
    }
    $a = "-mcp +game `"$game`" +net_allow_local 1 +net_local_port $port +port $($port + 1) +net_query_port $($port + 2) +hostname $run +sv_password $key"
    $s = Start-ServerProcess $a   # its own window, unfocused; output in $stage\server.out and server.err
    $procs['Server'] = $s
    for ($i = 0; $i -lt 300; $i += 2) {
        Start-Sleep 2
        if ($s.HasExited -or (Select-String -LiteralPath "$stage\server.out" -Pattern 'game\.load fail|Failed to load startup scene' -Quiet)) { break }
        if (Select-String -LiteralPath "$stage\server.out" -Pattern 'game\.load success' -Quiet) {
            $script:loaded = Get-Date
            return "SERVER READY, pid $($s.Id), port $port"
        }
    }
    Get-Content "$stage\server.out" -Tail 20
    throw 'Server did not load. Read the lines above.'
}

function Connect-TestClient([string]$who) {
    $before = Get-JoinCount
    $null = Send-Console $who 'connect local'
    if (Wait-Join $before 120) { "$who JOINED" } else { "$who DID NOT JOIN. Read $stage\server.out" }
}

function Start-TestClient([ValidateSet('A', 'B')][string]$who) {
    $n = @{ A = 1; B = 2 }[$who]
    $before = Get-JoinCount
    $id = [DrnMp.NoFocus]::Start("$engine\sbox.exe", "-joinlocal +instanceid $n +net_local_port $port +password $key -mcp -sw -w 1280 -h 720 +game `"$game`"", $engine)
    $c = Get-Process -Id $id
    $null = $c.Handle
    $procs[$who] = $c
    $state = $null
    for ($i = 0; $i -lt 300 -and !$c.HasExited; $i += 3) {
        Start-Sleep 3
        $state = & "$engine\bin\managed\sbox-cli.exe" --connect $c.Id --call instance_status 2>$null
        if ("$state" -match "local\.$run") { break }
    }
    if ($c.HasExited) { return "$who CLOSED while loading" }
    if (Wait-Join $before 60) { "$who JOINED" } else { "$who loaded but is not in the city yet. Sending connect local."; Connect-TestClient $who }
}

function Get-CityTime {
    $s = ((Get-Date) - $loaded).TotalSeconds
    $h = (12 + $s / 75) % 24
    '{0:00}:{1:00} in the city, {2:0.0} min since load' -f [math]::Floor($h), [math]::Floor(($h % 1) * 60), ($s / 60)
}

function Stop-TestServer {
    $null = Send-Console 'Server' 'quit'
    if ($procs['Server'].WaitForExit(60000)) { 'SERVER STOPPED' } else { 'Server is still running 60 s after quit. Note it before closing it.' }
}
```

**Then run these one at a time (MAIN).**

Copy the current files, including uncommitted work. It takes about 10 to 20 seconds.

```powershell
New-TestCopy
```

Expect `Not compiled: 0`. If not, go back to step 1 above. `Changed since compiled` lists files whose source is newer than the compiled copy. That can be a harmless date change, but recompile any door, glass or keypad file it names.

Start the server. Earlier starts took 10 seconds to 2.5 minutes.

```powershell
Start-TestServer
```

Expect `SERVER READY`. If Windows Firewall asks about `sbox-server`, choose Cancel: this run needs no outside access.

Check that the city loaded:

```powershell
Select-String "$stage\server.out" -Pattern 'openings installed|stores placed|ATMs placed|error|exception'
```

Expect the Downtown openings line with `blocked 0`, 3 stores and 5 ATMs. Save any error lines.

**Commands used later**

| Command | Does |
|---|---|
| `Send-Console A 'disconnect'` | Runs a console command in window A. Also `B` or `Server`. |
| `Connect-TestClient A` | Joins again from a window that is still open |
| `Get-CityTime` | Shows the approximate time in the city |
| `Get-Content "$stage\server.out" -Tail 20` | Shows the latest server lines |

## 2. Steps

Write down pass, fail or not seen for each step, with the time and a screenshot of both windows. Stop at a crash or a lost item. Otherwise note the fault and carry on.

### 2.1 Joining

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | MAIN | `Start-TestClient A` | `A JOINED`. If the command first says it is sending `connect local`, that is a known timing issue and still a pass. |
| 2 | MAIN | `Start-TestClient B` | `B JOINED`, and A is still in the city. |
| 3 | MAIN | `Send-Console Server 'status'`, then read the latest server lines | Two players, with the two accounts above. |
| 4 | Owner | Look at both windows. Press Tab. | Each has a body, 100 health and $500 in the bank. The scoreboard shows two different players. |
| 5 | Owner | In A, look through the hotbar. | Physics gun, tool gun, Keys and a Colt. The Colt is a setting for this run only. |
| 6 | Owner | Walk A up to B. | Each sees the other move smoothly, with a name. |

**If a window says `Package local.drnmp… wasn't found!`**, it did not load the test copy. Close it and run `Start-TestClient` again. Don't use `Start-LocalClient.ps1`, which leaves that part out.

### 2.2 Garage and gun dealer hatch

Go to **PARKER Building Materials**, the blue double door on the street by the spawn corner. Facing it from the street, the garage door is to its right. The button is inside, on the wall beside the garage door. (Read from the map survey, so confirm the way in.)

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | Owner | From outside, B aims at the garage door and presses Use, then clicks with Keys. | No prompt and no movement. |
| 2 | Owner | A goes inside and presses the button. | The door opens once, in about 4.5 s. Both windows show the same movement and play one roller sound. This also checks the fix for a garage jammed by step 1. |
| 3 | Owner | A closes it with the button. A aims at the door, presses M, opens Property and buys it. | A pays $50 and owns it. B's money does not change. |
| 4 | Owner | A left-clicks the closed door with Keys. | Lock sound in both windows. The door does not move. |
| 5 | Owner | B goes inside, presses the button, then tries Keys. | The door stays shut. Keys give the locked sound. The refused button press is silent, which is known. |
| 6 | Owner | A presses the inside button. | It opens for A, though it was locked. |
| 7 | Owner | A closes and locks it again. | It stays locked for step 2.6 and the restart. |

Next, the **AMMONATION** gun shop. The hatch is in the back wall of the small lobby.

| Step | Who | Do | Expect |
|---|---|---|---|
| 8 | Owner | Put A and B where both can see the hatch. A presses Use on it. | One side closes, then the other opens, in about 1.1 s. Both windows match. Both sides are never open together. |
| 9 | Owner | B presses Use straight after it stops. | It moves back once. |
| 10 | Owner | Leave a prop in the open side. A presses Use, then removes the prop and tries again. | Refused while blocked. Works once clear. |

### 2.3 Windows

Use three whole street-level windows close together: W1, W2 and W3.

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | Owner | A shoots W1 once with the Colt. | Both windows show it break from the same point, with one sound. The shards are gone after about a second. |
| 2 | Owner | B walks through W1. | B passes in both windows. |
| 3 | Owner | A looks at W2 from close up and presses Duck + Use. B then shoots it. | Wire mesh appears for both. The glass breaks but the mesh stays, and nobody can pass. |
| 4 | Owner | B looks at W3 and presses Run + Use. A shoots it with a full magazine. | Bulletproof glass for both. It never breaks, and both hear the hits. |
| 5 | Owner | A shoots at B through W3. | B loses no health. |
| 6 | Owner | A aims the tool gun at W1, holds Use and right-clicks. | W1 is whole for both, with no sound or shards. |

Upgrades are free and open to everyone at the moment. That is waiting for the owner's decision, not a fault.

### 2.4 Keypad

A needs an ordinary hinged door that nobody owns. Aim at one, press M and open Property. Pick one offered for $10.

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | Owner | A buys the door, then closes and unlocks it. | A owns it and pays $10. |
| 2 | Owner | A opens Q, then Tools, then Circuit's Door tool. Choose Keypad, set a PIN and click the door. | The keypad appears for both. If it doesn't, save the server log: Buildkit has not been seen on a DarkRP server before. |
| 3 | Owner | A clicks the same door again. | Refused. No second keypad. |
| 4 | Owner | B tries to fit a keypad to the door, then tries the Remover on A's. | Both refused. |
| 5 | Owner | A locks the door with Keys, enters the PIN, then uses the door. | It unlocks, then opens, for both. |
| 6 | Owner | A closes the door and leaves it unlocked. B tries to open it. | Refused: B has no access. |
| 7 | MAIN | With A aiming at the door: `Send-Console A 'rp_access 90071996842377218 use grant'` | A gets a private message with a code. |
| 8 | MAIN | Within 30 s, with A still aiming: `Send-Console A 'rp_access_confirm CODE'` | "Property access updated." The keypad stays. |
| 9 | Owner | B opens the door, then tries to lock it. | B can open it but cannot lock it. |

A guest who knows the PIN but has no access is refused. That is a known Buildkit gap. Use the commands above to share a door, because the Property page does not accept these test accounts.

### 2.5 Weather for a late joiner

A city day lasts 30 minutes and starts at noon. **Do this while it rains.** Afternoon rain falls about 3 to 7 minutes after the server loads, then every 30 minutes (33 to 37, 63 to 67). `Get-CityTime` should read between 14:30 and 17:00.

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | MAIN | About 5 minutes before the rain: `Send-Console B 'disconnect'` | B leaves. A stays in the city. |
| 2 | Owner | Within the minute before B returns, A breaks W1 again. Shoot W2 too if its glass has been repaired. | W1 open, W2 broken behind mesh, W3 bulletproof. |
| 3 | MAIN | Once it rains: `Connect-TestClient B` | `B JOINED` |
| 4 | Owner | Stand A and B together outside and look up in both windows. | Same grey sky, rain, light and fog at once. No Christmas night sky. |
| 5 | Owner | Move both under a roof. | No rain falls indoors in either window. |
| 6 | Owner | B looks at W1, W2, W3 and the garage. | B sees the same state as A, with no old shards or sounds. The garage is still closed. |
| 7 | Owner | At about 7.5, 37.5 or 67.5 minutes (18:00), look at the street lamps. | They come on in both windows at about the same time. |

The server repairs broken windows every 10 minutes. If W1 is whole in **both** windows at step 6, break it and repeat.

### 2.6 HUD and hotbar after reconnecting

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | Owner | A goes to the **Corner Shop** and buys two apples from the clerk. | The money shown falls by the price on screen. A has two apples. |
| 2 | Owner | A presses H, puts the apple on bar 1 and the Colt on bar 2, and leaves bar 2 active. In Settings, change the hotbar size. | The hotbar shows both. Wait a few seconds for the save. |
| 3 | Owner | Write down A's cash, bank, food, water and hotbar. | |
| 4 | MAIN | `Send-Console A 'disconnect'`, then `Connect-TestClient A` | `A JOINED`. B stays in the city. |
| 5 | Owner | Before opening any menu, press the number keys in A. | The keys work. Same shortcuts, bar 2 and size. |
| 6 | Owner | Check A's HUD. | Same money, no word "Unknown", and "Unarmored". A starts as a Citizen. |
| 7 | Owner | A aims at the locked garage and unlocks it with Keys. | A still owns it. Lock it again. |

Armour cannot be checked here: no shipped item is a rated vest. Use [UI Detail's editor steps](../Team/Round%201/UI%20Detail.md).

### 2.7 Store clerk handover

This uses the Corner Shop. Both players stand inside. A's name is on the business only for this run.

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | MAIN | `Send-Console Server 'rp_business_setowner downtown.general_1 90071996842377217'` | Server line `City -> OwnerAway`. The clerk stays and still sells. |
| 2 | Owner | B buys an apple from the clerk. | B pays the price shown and gets one apple. |
| 3 | MAIN | `Send-Console A 'rp_business_duty downtown.general_1 on'` | Server line `OwnerAway -> Staffed`. |
| 4 | Owner | Watch the clerk in both windows. B uses the counter. | The clerk stops selling at once, walks off and is gone within 10 s, in both windows. B sees the staffed shop, not the clerk's list. |
| 5 | MAIN | `Send-Console A 'rp_business_duty downtown.general_1 off'` | Server line `Staffed -> Grace`. |
| 6 | Owner | Wait. | After 60 s the server says `Grace -> OwnerAway` and one clerk returns, in both windows. |
| 7 | Owner | B buys another apple. | It works, and B is charged once. |
| 8 | MAIN | Send `rp_business_duty downtown.general_1 on` to A again, then `Send-Console A 'disconnect'` | `Staffed -> Grace` within about a second, then the clerk returns after 60 s. Bring A back with `Connect-TestClient A`. |

### 2.7a Map cleanup with both players connected

Run this last before the restart, because it removes every prop. The staff menu does not accept these test accounts, so the server console runs the cleanup. It is the same Sandbox cleanup, but it does not test the staff button or its permission check.

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | Owner | A spawns a crate in the street. B tries to pick it up with the physics gun. | Refused. If B can move it, prop protection was not working before the cleanup: write that down and skip step 7. |
| 2 | Owner | Stand both players where they can see an ordinary door, a whole window, the upgraded W3 and the crate. | Both windows show the same. |
| 3 | MAIN | `Send-Console Server 'cleanup'` | Server line `Cleanup complete. Removed …`. The crate goes in both windows. Both players stay connected and keep their items. |
| 4 | Owner | Look around in both windows, then walk past the garage and a ladder. | Every door, window, garage button and ladder is still there, in both windows. W3 is still bulletproof. |
| 5 | Owner | A opens and closes an unowned door. B does the same. Then A uses the garage button. | Each moves once, the same in both windows, with one sound. A still owns the garage. |
| 6 | Owner | A shoots a whole window once with the Colt. B walks through it. | It breaks in both windows, and B passes in both. |
| 7 | Owner | A spawns a new crate. B tries the physics gun, then the Remover. Swap: B spawns one and A tries. | All refused. Each player can still move and remove their own crate. |
| 8 | Owner | Go to the Corner Shop. | **Write down what you see.** Reading the code suggests the counter and shelves go and don't return until the restart. |

### 2.8 Restart

| Step | Who | Do | Expect |
|---|---|---|---|
| 1 | Owner | Write down both players' cash, bank, items and hotbars. A locks the garage. | |
| 2 | MAIN | `Stop-TestServer` | `SERVER STOPPED`. Both windows leave the city, and neither becomes a host. |
| 3 | MAIN | `Start-TestServer` | `SERVER READY`, with the same data. |
| 4 | MAIN | `Connect-TestClient A`, then `Connect-TestClient B` | Both join. |
| 5 | Owner | Compare with step 1. | Same money, items and hotbars. A still owns the garage and the $10 door. |
| 6 | MAIN | `Send-Console Server 'rp_business_list'`, then read the latest server lines | `downtown.general_1` still belongs to A, with nobody on duty. |
| 7 | Owner | Look around the city. | It is noon again. Windows are whole, with no upgrades. The clerk is at the Corner Shop. |
| 8 | Owner | Check the garage lock and the $10 door. | **Write down what you see.** No code was found that saves a door's lock or a fitted keypad, so expect both to be gone. |

### 2.9 Finish

Close both game windows normally, then run `Stop-TestServer`. Copy `$stage\server.out` and the screenshots to `Docs/Team/evidence/multiplayer/`, and remove the server password first if it appears. The test data stays in `$data` until someone deletes it.

## 3. What this run cannot show

- **Two people acting at the same moment**, such as both pressing one garage button. One person cannot hold keys in two windows. See [Doors, two players, steps 2, 3, 8 and 9](../Team/Round%201/Doors.md).
- **Staff tools, garage sharing and sharing from the Property page.** They accept only real Steam accounts.
- **Real Steam sign-in, slow connections and downloads.** Both windows use a direct connection inside this PC.

## 4. Results so far

None of these is a two-player pass, and none used the current files on the master build.

| Seen | Build | Result |
|---|---|---|
| Server start | Steam, 20 to 22 December | Loaded in about 10 s, and once in 147 s. Downtown openings installed with 0 blocked; 3 stores and 5 ATMs placed. |
| One client joining DarkRP | Steam, 20 to 22 December | Joined in 13 to 34 s, after loading the test copy first. On two starts the client dropped within a second and a later try worked. |
| One client joining without the test copy | Steam, H1-01 | **Failed:** `Package local.drnlocalmp wasn't found!` |
| A client with a test account joining an editor session (not DarkRP) | Master, 21 December | Joined twice, in about 18 and 20 s, beside an editor on the same Steam account. |
| Two clients at once | Any | Never tried. |

# Other acceptance runs

These older checks are still wanted, but they were not rechecked in this round. **Run each on a new copy and new data:** close the PowerShell window, then start again from section 1. For default settings, run this after `New-TestCopy` and before `Start-TestServer`:

```powershell
$null = New-Item -ItemType Directory -Force $data; Set-Content "$data\settings.json" "{}"
```

The offline commands below, and `node ServerTests/Contracts/check.mjs`, need PowerShell 7 (`pwsh`) or Node. Neither was found on this PC on 22 December. Use the [operator runbook](Runbook.md) for the offline suite and acceptance records.

## Two-client run for the coordinator

Use an isolated local.darkrp_next dedicated bundle with fresh data, default settings, enabled modules and a map with level static ground. For local QA use [two indexed clients on one PC](Runbook.md#one-pc-indexed-local-clients-qa-131). A and B are distinct non-admin identities verified on the dedicated host. Indexed accounts can receive scoped prop grants. Verify staff denial for both (CFG-198). Positive authenticated staff, Steam and Workshop qualification remain outside scope. Begin with the test server stopped. Capture both screens, F6 replies, chat and host diagnostics. Wait at least half a second between commands. Record build, map, time, actual results and paired logs per row. Run in order.

| ID | Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- | --- |
| no-player-host | QA-HOST, test server offline | A looks for player hosting and attempts local multiplayer creation if offered. B checks for a joinable session hosted by A. | Hosting unavailable or rejected. Neither client creates a lobby. | Close launch menus. Stop any unintended session and flag failure. |
| dedicated-join | QA-HOST, clients disconnected | Operator starts one dedicated instance. A joins first, B joins after A spawns. | Both spawn on the same dedicated instance. Confirm distinct account and connection IDs, two fresh profiles, one dedicated session and no client host or extra lobby. | Keep both connected. |
| private-status | Both spawned | A runs `rp help`, then each runs `rp status` in turn | Both start Citizen at $500. Each sees only their own transient reply. Neither private response reaches retained chat or logs. | Close the reply panel after capture. |
| menu | Both spawned | A opens `rp_menu`, presses Escape and checks mouse aim. Reopen and choose Status by keyboard. Repeat at a smaller resolution and again after the reconnect case. | Menu fits, cursor releases, aim resumes and only A receives one status reply per selection. No stale menu after reconnect. | Close any open panel. |
| rejection | Both Citizens | A tries `rp start`, switches with `rp courier`, then aims at their feet and retries start | Both starts denied, no route or credit. B sees no A feedback. | Keep A as Courier. |
| delivery | A aims at an identifiable ground point 300–900 units away | A runs `rp start`, then `rp deliver` from pickup. B tries `rp deliver`. After 3 seconds A walks within 110 units of the drop, aims within 40 units of the point and runs `rp deliver` twice. | Early or distant attempt and B denied. A earns $75 once, retry denied. Only A sees route and payout. B remains at $500. | Both record `rp status`. |
| reconnect | A starts another valid route | A disconnects, rejoins with the original index while B stays and tries `rp deliver` | A retains the same account ID on a new connection and returns Citizen at $575 without a route or stale reply. B stays connected and receives no A replies. | A checks status. |
| prop-grant | A spawns two ordinary props | B tries axis locks on both. A uses Inspect → Share prop to allow B axis locks on one, then revokes. B retries both after each change. | Denied on both, allowed only on the selected prop, then denied on both again. | A revokes all and removes props. |
| restart | Both connected | Operator stops dedicated server. Confirm both disconnect and no session remains before restarting with the same data. Both rejoin and run `rp status`. | Neither becomes host. Both return Citizen, A at $575 and B at $500. | Disconnect both, stop test instance and retire disposable data. |

Before signoff inspect the client artifact for private implementations and verify delivery recipients with RPC diagnostics. A quiet B console alone cannot exclude local filtering.


## Supplemental dedicated map checks (QA-14)

Run separately from the default-payment checklist. Keep its nine IDs and two signoff records unchanged. Use a disposable installation with default operator pay of 75 and two verified maps designated **Map A** and **Map B**. Use their actual normalized package or numeric IDs for [map overrides](../Configuration/README.md) under `FileSystem.Data/darkrp/maps/<id>.json`. Set A to `{"DeliveryPay":81}` and B to `{"DeliveryPay":92}`. Use two non-host accounts, P and Q. Only the operator runs settings commands on the dedicated host.

Record UTC, build, requested and loaded IDs, startup warnings, `rp_settings_status` output and both client logs per step. Repeat the courier procedure in the delivery row when checking pay. Compare balance changes, since profiles persist. For transitions use the same server process unless a restart is specified.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Fresh Map A launch | Operator checks status after scene startup. P completes a route while Q observes. | A selected, pay 81, P gains 81 once and Q receives no private reply. | Record balances and clear routes. |
| A active, valid B | Operator changes to B and checks status. Q completes a route. | B selected, pay 92, Q gains 92 once. No A value persists. | Keep B files and data. |
| B active | Operator stops and restarts on B. Both players rejoin. Check status and balances. | B still pays 92, balances persist, jobs reset. | Keep B active. |
| Same B, valid snapshot | Operator changes B pay to -1, runs `rp_settings_preview`, `rp_settings_reload`, then status. | Validation fails. B retains 92. Preview makes no change. | Leave B invalid and switch to A. Confirm A pays 81. |
| A active, invalid B | Operator changes to B. Check status before and after P attempts to join or work. | B reports no active settings. Gameplay cannot use 81, 92 or operator defaults. No reward. | Keep B selected and record failed attempt. |
| Failed B selection | Operator restores B pay to 92, previews, checks status, reloads and checks again. P reconnects and completes a route. | Preview alone leaves settings unavailable. Reload activates B and P gains 92 once. | Clear routes and retain logs. |
| Controlled fallback available | Operator requests a map known to fail and observes which launch map actually loads. P and Q rejoin. | Status and pay match the single loaded launch map. Missing or ambiguous launch maps must leave settings unavailable. | Disconnect both clients, stop the instance and retire disposable data. |

Mark unavailable scenarios pending, including fallback if no controlled reproduction exists. For offline coverage run `node ServerTests/Contracts/run.mjs` and separately `pwsh -NoProfile -File ServerTests/Contracts/CheckMaps.ps1` with PowerShell 7. The latter compiles startup and settings in memory against doubles. Neither check proves that the engine has loaded the launch map before host initialization or that transitions invoke the hook.

## Courier event recipients (QA-18 through QA-20)

Run `pwsh -NoProfile -File ServerTests/Contracts/CheckDelivery.ps1` in a fresh PowerShell process. It extracts the [public example](../DeliveryEvents.md), compiles it with the actual server command handler, delivery API, event publisher and profile logic, and simulates the engine, settings access, storage and reply boundary. A passing simulation cannot establish disk durability or network recipients. Add `-EngineCompile` with `FACEPUNCH_ENGINE` set for a separate compile of the example, MarketActivity and delivery API against installed engine assemblies with a manager shell. The Node suite checks reply source patterns separately.

For live verification use a fresh isolated dedicated instance with the delivery API present, default balances, two distinct clients A and B, and the documented listener bound on the server. Confirm the test build includes the event code before collecting evidence. Use paired consoles, host logs, private journal inspection and actual recipient diagnostics. Keep account IDs, tickets and receipts out of shared evidence.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| A carries a parcel, B is idle | A attempts an early drop. B tries to deliver without a route. | No credit or event. Each denial goes only to its caller. | Keep A's route active. |
| A reaches the drop | Follow the delivery row and retry after the cooldown. Compare the server receipt and the two balances. | One saved credit, one server listener message for 75, A at 575 and B at 500. Only A receives the payout reply. Neither client receives the server event or its account and receipt fields. | Save redacted observations and clear the route. |
| Rebind the example once and switch roles | B completes one delivery while A watches. Then unbind the example and repeat with B. | Only B receives each payout. The rebound listener logs once for the first delivery and stays silent after disposal. Both legitimate deliveries pay once each. | Dispose listeners, disconnect clients and retire the test data. |

Keep the role reversal in a separate disposable run or after the base restart case so its extra payouts do not alter baseline expectations. Attach recipient diagnostics to the existing `rpc-recipients` record and inspect the client build for `DeliveryCompleted` and `TryObserveDeliveries` under `client-artifact`. If host instrumentation or recipient diagnostics are unavailable, leave that evidence pending.

## Private shop browsing (QA-21 through QA-23)

Run from the project root in a fresh PowerShell process with a current C# compiler.

```powershell
pwsh -NoProfile -File ServerTests/Contracts/CheckCommerce.ps1
```

This separate in-memory compile defines SERVER and exercises the actual `rp_shop` command, dispatch, session checks, reply code, startup, catalog and pricing with the two PaperMill resources. The engine, configuration loading, time, storage, mounted resource enumeration and RPC transport are simulated. The test checks the owner filter and recipient argument at send time. Only live recipient diagnostics can establish network delivery.

For supplemental acceptance use a fresh isolated dedicated build containing Commerce, a mounted [PaperMill pack](../../Examples/Addons/PaperMill), and the [sample prices](../Configuration/shop-prices.example.json) in server `FileSystem.Data/darkrp/shop-prices.json`. Enable Characters, Economy, Commerce and Inventory. Start with two distinct non-admin accounts A and B and record their balances. Keep host and paired client logs with UTC timestamps and an RPC recipient trace. Space commands at least half a second apart except during the cooldown test.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Both spawned, approved sample loaded | A runs `rp_shop` while B watches. B then runs `rp_shop 1`. | Only the requesting connection receives its own reply. Notebook costs 25 with limit 8, then postcard costs 5 with limit 50. Neither balance changes. | Save both recipient traces. |
| Both connected | A tries `rp_shop -1`, `rp_shop 2147483647` and `rp_shop 2`. Then send two page-one requests within 250 ms while B requests page one. | Invalid pages give usage. Page two has no listings. A's second rapid request is suppressed if both arrived inside the window. B remains independent. | Confirm server timing or mark timing pending. Retry after cooldown. |
| Operator sets postcard StockLimit to 0 on disk | B attempts `rp_shop_refresh`. A browses before and after the operator runs the command on the host console. | B cannot activate changes. Only the host refresh hides the postcard. | Retain this one-item snapshot. |
| Operator sets notebook Cost to 0 | Host runs `rp_shop_refresh` and A browses again. | Host records rejection. A still sees only the notebook at 25. No free listing appears. | Restore sample prices, refresh and verify both entries return. |
| Test installation with backed-up settings | Operator disables each required module separately via `rp_settings_reload`. A tries to browse after each change. | No listing under any disabled module. Characters may prevent admission or suppress replies. Other gates return private unavailability. | Restore settings after each attempt, reload and reconnect as needed. Compare balances, stop capture and retire the instance. |

Keep this evidence supplemental to the existing acceptance IDs. If transport diagnostics are unavailable, leave recipient verification pending even when the other console is quiet. A listing limit describes configuration only. Browsing must never debit an account or grant an item.

## Private payments and restart (QA-CENTRAL)

Run separately on a fresh dedicated instance with accounts A and B at 500 each, Characters and Economy enabled. Include an uninvolved third client C for [private delivery and reconnect evidence](Runbook.md#private-delivery-and-reconnect-evidence-qa-220). Capture sender, receiver, C and host observations plus RPC destinations. Leave bystander privacy pending without C or recipient diagnostics. Redact Steam IDs and quote codes in shared evidence. Wait at least half a second between commands.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Both profiles ready | B uses `rp_pay` and verifies the displayed ID against the host record. A opens Payments in `rp_help`, presses P, enters B’s exact ID and 75, and requests a quote. | A alone sees the quote and code. B receives no quote. Both balances stay 500. No automatic confirmation. | A waits over 30 seconds and tries `rp_pay_confirm <code>`. Expect expiry with no balance change. |
| A requests another quote using `rp_pay <B-account-ID> 75` | B disconnects and rejoins before A confirms within 30 seconds. | The old quote fails. A and B retain 500. Record timing so expiry cannot mask a reconnect defect. | Discard the old code. Repeat if the reconnect took too long. |
| Both online again | A requests a fresh quote, confirms once, then repeats the same confirmation. | One matching transfer. A has 425 and receives the debit reply. B has 575 and receives the credit reply. No other account receives either reply. Replay cannot change balances. | Record both `rp status` replies. Request a new quote and leave it unconfirmed. |
| One pending quote | Operator restarts the server using the same private profile and transfer data. Both reconnect. A retries the pending code. | The pending quote is unavailable. Balances remain 425 and 575. Record restart time separately from expiry. | Preserve redacted evidence, then stop the isolated instance. |

These observations supplement the existing acceptance records. A client showing no text does not prove the server excluded it from RPC delivery.

## Private purchases and inventory (QA-CENTRAL)

Use a fresh isolated build with the purchase commands, two distinct accounts A and B at 500, no holdings and the approved PaperMill example. Enable Characters, Economy, Commerce and Inventory. Capture host and paired client logs with UTC and actual RPC destinations. Redact codes and account IDs. Allow at least half a second between requests.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Both profiles ready | A requests `rp_buy papermill.notebook`. B checks inventory. | Only A receives the 25 quote. No charge or grant. B sees only B's empty inventory. | Keep A's private code for the next step. |
| Quote younger than 30 seconds | A uses `rp_buy_confirm <code>`, repeats it, then checks `rp status` and runs `rp_inventory`. | One debit to 475, one notebook, one committed receipt. Only A receives the purchase replies. B remains at 500 with no notebook. | Record redacted balances, counts and server receipt correlation. |
| Same private data | Operator restarts the instance. A and B rejoin. A checks inventory from the guide, then B checks their own. | A retains one notebook, B has none. Verify separate destinations, native B shortcut, PgUp/PgDn, Back and stale panel dismissal. | Keep data for the final rejection. |
| A requests a fresh notebook quote | Host changes only the notebook limit from 8 to 7 and refreshes before confirmation. A submits the pending code before expiry. | Reject the changed offer. A still has 475 and one notebook. No other client receives the denial. | Restore the price file and refresh. Disconnect both clients and retire the disposable instance. |

If acknowledgement is lost, reconcile inventory and balance before requesting another quote. A fresh quote can authorize a second purchase. Keep this run supplemental to the original eleven records.

## Guide actions (QA-26)

On the disposable two-account instance above, before purchasing, A opens Shop, presses Q and enters `papermill.notebook`. Try Escape with Enter first, then reopen and submit with Enter and click together. Expect zero requests on cancellation and one private quote on submission. Wait over 30 seconds without confirming. Both balances and inventories must remain unchanged.

With a registered door in view within 110 units, A opens Property. Opening alone and Escape with a click must send nothing. Reopen and double-click Inspect door. Expect one request and one reply to A only, matching `rp_property`. Repeat aiming away and after changing maps. Verify no stale group or price, title changes or charges. Capture host recipient evidence and both clients' views, then retire the disposable instance after the purchase checks.

## Advisory polls (QA-28)

On a fresh dedicated instance mount Willow Quay and its exact reviewed proposal. Use a 20-second duration and 75% quorum. With A and B ready, host opens `rp_poll_open willowquay.riverside`. Record one opening announcement. A enters `rp_ballot` and explicitly submits choice two. B enters `rp_vote` and votes for the same choice. Compare host destinations with both clients. Only the requester receives each view and acknowledgement.

Reconnect A and retry before expiry. Expect no second vote. At 20 seconds expect one public result of 2/2 for A drinking fountain, without account names. Reopen, retry the old ID, then disable Voting and reload. Expect no stale vote or aggregate for the canceled poll. Check outstanding UI after session changes and network delay. Restore defaults, remove the disposable policy and retire the instance.

## Which script covers each two-player row

The 73 rows of the two-player bucket in `Status.md`. "Checks" means the script passes or fails something for the row, often only part of it. "Look" means it only records something for a person to judge. Scripts are in `Tools/Multiplayer/Scenarios/` (`Run.ps1`); "(input)" ones run with `Run-Input.ps1`. A dash in both columns: no script, a person has to run the journey. As of 23 December: 68 rows have checks (none of the new ones has run), 4 only record (U5-52, U6-44, D-80, C-01), 1 has no script (U5-58).

| Row | Checks | Look | Ticked |
|---|---|---|---|
| H1-01 | `98-release` | `10-join` | |
| H1-11 | `62-courier`, `90-restart`, `92-crash` | - | |
| H1-17 | `93-upgrade` | - | |
| H1-19 | staff (input), `96-staffdata` | - | |
| P-11 | `66-store` | - | |
| P-13 | `61-disabled-vehicles`, `82-property-sale`, `84-property-race`, `86-door-gates`, `87-vehicles` | - | |
| P-21 | `50-comms`, `71-mail` | - | |
| P-34 | `90-restart`, `94-returning` | - | |
| U1-05 | `98-release` | - | |
| U1-06 | journeys (input) | - | |
| U1-09 | journeys (input) | - | |
| U1-12 | journeys (input) | journeys (input) | |
| U1-42 | staff (input) | `78-reports` | |
| U2-11 | `78-item-manage` | - | |
| U3-15 | `76-sharing` | - | |
| U3-17 | staff (input) | `78-reports` | |
| U3-21 | journeys (input) | - | |
| U3-22 | `76-sharing` | - | |
| U3-37 | journeys (input) | - | |
| U3-38 | journeys (input), `50-comms` | staff (input) | |
| U3-50 | `50-comms` | `50-comms` | |
| U4-03 | `67-election` | - | |
| U4-09 | `72-stock` | - | |
| U4-12 | `82-property-sale`, `86-door-gates` | - | |
| U4-16 | `87-vehicles` | `87-vehicles` | |
| U4-19 | `67-election` | - | |
| U4-20 | `42-custody`, `68-police` | - | |
| U4-31 | `78-reports` | staff (input) | |
| U4-32 | staff (input) | staff (input) | |
| U4-43 | `97-performance` (with `-Full`) | `97-performance` | |
| U4-44 | `97-performance` | - | |
| U5-12 | `76-sharing` | - | |
| U5-17 | `98-release` | - | |
| U5-19 | staff (input) | - | |
| U5-20 | `90-restart`, `94-returning` | - | |
| U5-22 | `70-business`, `87-vehicles`, `88-guest-pass` | - | |
| U5-24 | journeys (input) | - | |
| U5-25 | `10-join`, `94-returning` | - | |
| U5-26 | journeys (input) | - | |
| U5-28 | `63-equipment`, `94-returning` | `63-equipment`, `94-returning` | |
| U5-30 | `30-property`, `82-property-sale`, `90-restart` | - | |
| U5-31 | staff (input) | staff (input) | |
| U5-50 | journeys (input) | - | |
| U5-52 | `82-property-sale` | `82-property-sale` | |
| U5-58 | - | - | |
| U5-62 | `92-crash`, `99-integrity` | - | |
| U5-63 | `97-performance` (with `-Full`) | `97-performance` | |
| U6-06 | `98-release` | - | |
| U6-31 | `76-sharing` | - | |
| U6-37 | `30-property`, `82-property-sale`, `87-vehicles` | - | |
| U6-41 | staff (input) | staff (input) | |
| U6-44 | `82-property-sale` | `82-property-sale` | |
| U6-45 | `92-crash`, `93-upgrade`, `98-release`, `99-integrity` | - | |
| B-05 | `66-store`, `80-doors`, `83-shop-building` | - | |
| B-23 | `44-medical`, `69-medical`, `88-ambulance` | - | |
| B-24 | `73-fines` | - | |
| B-31 | `45-government` | `67-election` | |
| B-48 | `45-government`, `66-store` | - | |
| D-03 | `10-join` | - | |
| D-79 | `97-performance` | - | |
| D-80 | - | `97-performance` | |
| R-06 | `41-windows`, `46-panes`, `49-windows-restart`, `89-glass` | - | |
| R-43 | `96-staffdata` | - | |
| R-59 | `40-party` | `40-party` | |
| R-62 | `50-comms` | - | |
| R-70 | `76-sharing` | `40-party` | |
| R-78 | `42-custody`, `68-police` | - | |
| C-01 | - | `50-comms` | |
| L-01 | `79-logs` | - | |
| L-02 | `79-logs` | - | |
| L-03 | `79-logs` | - | |
| L-04 | `79-logs` | - | |
| L-05 | `79-logs` | - | |
