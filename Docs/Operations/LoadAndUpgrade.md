# 64-player load harness and upgrade rehearsal (design)

Status, 2026-12-19, for the Coordinator's `Docs/Plan.md` items "Qualify 64 players through measurement" and "updates and rollback". Owner: Ops & Performance.

- **Built:** Load.Economy (`Tools/Ops/Load/Economy`, run with `Tools/Ops/Load/Run-DrnLoad.ps1`): players, bank payments (v1 and v4 intents), purchases, item pickups (v8 rows), deliveries, staggered salary, reconnects and a restart, with growth curves and the `Load` budgets. First result and finding: [Performance.md](Performance.md#64-players-economy-load-toolsopsload).
- **Built:** Load.Building (`Tools/Ops/Load/Building`, `Run-DrnLoad.ps1 -Lane Building`): prop spawns, dupe pastes, physgun access checks, undo, reconnects and the protection sweep, on QA's Protection doubles, with the `LoadBuilding` budgets. Physics Safety's guards can't run without the engine. Result: [Performance.md](Performance.md#64-builders-building-load-toolsopsload-building-lane).
- **Built:** the upgrade rehearsal, `Tools/Ops/Rehearse-DrnUpgrade.ps1`, steps 1–8 below. Its reports go to `Docs/Team/evidence/ops/rehearsal-*.md` with `-Record`.
- **Added since:** ATM withdrawals and give cash (intent v2), 0.1 per player-minute each; `--pace` (run at real speed, used by the live-backup test); `--continue`; each operation's write span (first file opened to last closed).
- **Added 2026-12-22:** hotbar layout and equipment saves (0.25 of each per player-minute, read then commit through the production revision store).
- **Not built yet:** hunger and stamina, property purchases, `-InMemory`, and a separate Markdown summary per load run.
- **Differences from the design:** salary is one settlement per tick (as `SalaryRotation` does), not all 64 at once; the default run is 20 minutes, because before Server v2's warm-cache fix a 2-hour run takes hours. The harness builds against commits from 98663d1 (item pickups) on; older commits lack the production calls it makes.

## 1. Load harness: `Tools/Ops/Load/`

### What can run without the engine

QA's suites already compile production server code against small stand-ins:

- **Gameplay** (`ServerTests/Gameplay/Gameplay.csproj`): profiles and the payment and transfer journals (`Core/Server/Accounts`), `GameManager.Payments`, banking and cash, salary schedule and settlement, purchases, deliveries, hunger, equipment state, layouts, the starting loadout, and the property journal.
- **Protection** (`ServerTests/Protection`): prop spawn admission, the build-burst limit, model policy, paste and duplicator checks, undo and quotas.

The scene, physics, networking and Razor UI can't run outside the engine. The harness measures DarkRP Next's own server work, the part this project controls, and says so in every report.

### Shape

Two console projects, so each keeps its own stand-ins:

- **Load.Economy**: the same production sources as Gameplay. Storage is a real folder under `.data_drn\runs\ops\load\data-economy` (deleted after the run unless `-KeepData`), so disk cost is included; `-InMemory` matches the benchmark's storage instead.
- **Load.Building**: the same production sources as Protection.

To avoid copying QA's file lists, I'll ask QA to move each suite's `<Compile Include>` list of production files into `ServerTests/<Suite>/Production.props`. Their csproj and mine would both import it, and QA keeps ownership. Until then I copy the list and check it for drift.

### Workload: `Tools/Ops/Load/workload.json`

The workload is versioned. Rates are per player and per simulated minute, with randomized timing and a fixed seed so runs repeat exactly. Defaults:

| Action | Default | Production path |
|---|---|---|
| Players | 64, with ~1 reconnect per player every 30 min (cold open) | `Profiles.Open` / `LoadMany` |
| Bank payment, give cash | 0.33 / 0.1 per min | Transfer intents v1, v2, v4 |
| Shop purchase | 0.2 per min | Purchase journal |
| Courier delivery | 0.25 per min | `Delivery` |
| Salary | all 64 at once every 300 s (the worst tick) | Salary settlement |
| Hunger and stamina update | 1 per s | `HungerSession` |
| Hotbar layout and equipment saves | 0.5 per min | `DrnRevisionStore` |
| Item pickup credit | 0.1 per min | Profile v8 rows |
| Property purchase | rare (0.01 per min) | Property journal |
| Prop spawns (Building lane) | 16 builders, bursts of 1 per 2 s, occasional paste | Spawn admission, burst, model and paste policy |
| Server restart | once, halfway through | Cold replay of the grown history |

The default run is 2 simulated hours at the sbproj `TickRate` (50, so 360,000 ticks), running as fast as the machine allows.

### Measures and budgets

Budgets come from a new `Load` section in `budgets.json`:

- **Per tick:** DarkRP Next work, meaning the sum of operations due in that tick. Reported as p50, p99 and max, plus the count of ticks over 20 ms, against ≤ 5 ms average and ≤ 10 ms p99.
- **Per operation type:** latency p50, p95, p99 and max, plus reads and managed bytes allocated. Each operation is held to ≤ 4 ms median.
- **Growth curves:** each operation's cost against transfer-history size at every 10% of the run. This catches linear growth directly, and gives the before and after for Server v2's warm-cache change.
- **Restart and data:** restart time, data size on disk, and file count.
- **Ops checks at that size:** `Test-DrnData` on the resulting data folder (the harness must write data the checker and the server accept), plus how long a backup and a restore take.

The harness writes `Docs/Team/evidence/ops/load-<commit>-<time>.json` and a short Markdown summary. It also adds a server row to `Performance.md`.

### Limits, stated in every report

- One thread stands in for the main thread. Engine work, physics, networking and snapshots aren't counted.
- Prop spawns cover the admission policy only, not physics.
- Client-to-server RPCs aren't included; the harness calls the host methods that would serve them.
- The machine is a dev PC while other roles build, so every claim is based on two runs, not one.

## 2. Upgrade rehearsal: `Tools/Ops/Rehearse-DrnUpgrade.ps1 -From <ref> -To <ref>`

Everything happens in `.data_drn\runs\ops\rehearsal\`, emptied at the start; its large copies are deleted at the end unless `-Keep`.

1. `git archive` both commits. The `-From` tree becomes the "installed" server: `install\`, plus `data\` filled by Load.Economy built at `-From`, so the data is real old-version data written by old code.
2. **Upgrade backup:** run `New-DrnRollbackPoint` on the install and data.
3. **Upgrade:** replace the install with the `-To` tree. Run `Test-DrnInstall` on it, with the point's install manifest to list the changed files.
4. **New code reads old data:** Load.Economy built at `-To` runs in verify mode. It does a cold open of every profile, a full replay, and property and store reads. Any refusal fails the rehearsal.
5. **New code writes:** a short load at `-To`, so new-version rows exist.
6. **Can `-InstallOnly` work?** In a copy, Load.Economy built at `-From` opens the data written at `-To`. The result tells the operator whether this upgrade can be rolled back keeping today's data, or needs the data rolled back too. That turns the manual judgement in Rollback.md into a measured answer for each release pair.
7. **Rollback:** run `Invoke-DrnRollback`. The install and data must match the point byte for byte. `-From` code opens the rolled-back data. The moved-aside folders must hold the `-To` state.
8. **Report:** `Docs/Team/evidence/ops/rehearsal-<from>-<to>-<time>.md`, a pass or fail per step, with timings.

It never uses `.drn-data`, a real server folder or the Steam install. Starting a real `sbox-server` on the rehearsed copy stays the Coordinator's local run.

## Order and size

1. Load.Economy with payments, salary, purchases, reconnects and restart, plus the growth curves. This is the most valuable part, because it measures the known tick risk.
2. The upgrade rehearsal: it reuses Load.Economy as the old-data writer and the new-code reader.
3. The remaining economy actions, then Load.Building.

Each step is committed and reported as it works.
