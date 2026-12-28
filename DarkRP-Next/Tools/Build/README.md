# Build queue and patch integration

## Lines to use (from the repository root)

Waiting can take long: start these in the background.

Your own heavy run, in place of creating `drn-build.lock` by hand:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/PreReport.ps1 -Role <role> -Queue
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role <role> -Run "<your command>"
```

MAIN's full suite (MAIN goes to the front by name):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role main -MemGB 8 -Run "Tools/Test-All.ps1 -Role main"
```

A script that creates `drn-build.lock` itself (`Tools/Multiplayer`, `Tools/Ops/Perf`) goes through with `-SelfLocking`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role multiplayer -SelfLocking -Run "Tools/Multiplayer/Run.ps1"
```

A Git Bash script, in place of its `drn-build.lock` loop and `rm`:

```bash
. Tools/Build/queue.sh; drn_queue <role> || exit 1
```

Who holds a slot and who is waiting:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Status
```

Integrate waiting patches (check first, then write; MAIN commits):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Integrate.ps1 -List .data_drn/tmp/main/reviewed.txt
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Integrate.ps1 -List .data_drn/tmp/main/reviewed.txt -Apply
```

## Queue rules

- Up to 3 slots (`DRN_BUILD_SLOTS`). A second or third job starts only with its `-MemGB` (default 4) plus 2 GB free. The first always starts.
- MAIN and `-Priority` go first, then arrival order. Nobody passes the head of the queue. One slot per role. `-Exclusive` runs alone.
- While slots are held, the queue holds `%TEMP%\drn-build.lock`, so old scripts wait or refuse as before. While an old script holds it, the queue waits.
- After 10 minutes of holding the lock, the queue lets running jobs finish and leaves the file free for 20 seconds so old scripts can get in.
- A slot whose processes have ended is freed. An old-style lock is moved into `.data_drn/tmp/buildqueue/` only when it is over 20 minutes old and no dotnet, s&box, test or build process is running, seen twice a minute apart. Never delete it by hand.
- Do not use the queue while you already hold the lock yourself: it would wait for you.

## Integrate

The list has one patch path per line, applied top to bottom; `#` starts a comment. It works on a copy of the working tree, so other chats are not disturbed. It compiles with `PreReport.ps1` and tests with `Test-All.ps1`. Only when something fails does it run more, to find the patch that causes it (or that the failure was there without any patch). Each patch ends up `passed`, `already in the tree`, `DOES NOT APPLY` or `FAILS: <what>`.

`-Apply` writes the passed patches, and nothing if one of their files changed during the run or a failure did not repeat. It never commits. `-Only <regex>`, `-SkipCompile`, `-SkipTests` shorten a run; `-SboxDir` picks the engine (default: `FACEPUNCH_ENGINE` if it is not Steam's, else the local master build). Logs and `report.txt`: `.data_drn/test/<role>/integrate/`. Exit 0 all good, 1 some patch failed, 2 nothing could be checked or written.
