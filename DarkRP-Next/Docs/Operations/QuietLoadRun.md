# Quiet-PC load run (MAIN)

Three offline runs that settle H1-16's server share and U5-63's server rows. No editor, no game window.

**Quiet PC first.** Close the editor and test servers you started. No other build, test or agent turn may be writing to disk. Never close the user's own game; if it is running, do not run these.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Status
```

It must show nothing held or waiting. `-Exclusive` then keeps the queue empty while each run goes. Run them one at a time, from the repository root.

1. Economy, three seeds (about 1 minute each):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role main -Exclusive -Run "Tools/Ops/Load/Run-DrnLoad.ps1 -Seed 1 -TraceTicks -Record"
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role main -Exclusive -Run "Tools/Ops/Load/Run-DrnLoad.ps1 -Seed 2 -TraceTicks -Record"
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role main -Exclusive -Run "Tools/Ops/Load/Run-DrnLoad.ps1 -Seed 3 -TraceTicks -Record"
```

2. Building:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role main -Exclusive -Run "Tools/Ops/Load/Run-DrnLoad.ps1 -Lane Building -Record"
```

3. Server cost:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role main -Exclusive -Run "Tools/Ops/Perf/Measure-DrnServerCost.ps1"
```

## Pass

- Every command exits 0. Each load run ends `0 over budget` with no `MISSING` or `UNRUN` line; server cost ends `0 over budget` with no `missing` count.
- **All three** economy seeds pass. One good seed out of three is a fail, not a pass.
- Do not add `-NoRestart`: the restart row is then unmeasured and fails.
- Record the commit (`git rev-parse --short HEAD`; `-wt` in a result name means uncommitted code was measured) and that the PC was quiet.

## If it fails

Do not re-run until it passes. Send the result file names and the `OVER`, `MISSING` or `UNRUN` lines to the owner:

| What fails | Read | Owner |
|---|---|---|
| Economy tick p99 or worst tick | `tickTrace` in the JSON: `Slowest.Name` and whether the time is `WriteStreamMs`, `ReadMs` or `GcPauseMs`. `layout-save` or `equipment-save` point at `DrnRevisionStore`; `pay`, `delivery` or `pickup` writes at the transfer journal | Server and Data |
| Building rows | the operation named in the row | Protection |
| Server cost rows | the operation named in the row | Server and Data |
| Build or harness error | the last lines of the output | Performance |

A stall of hundreds of ms in one file call with `GcPauseMs` 0 is the disk or a scanner. It still fails the run; say so in the report, and repeat once on the dedicated host if there is one.

## Not settled by these runs

The harness has no engine, network or clients. H1-16 still needs the real 64-client run, and U5-63 the client probe (`Invoke-DrnPerfClient.ps1` or `Invoke-DrnPerf.ps1`, visible window) and network rates.
