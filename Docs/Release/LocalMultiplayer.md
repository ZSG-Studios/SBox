# Local multiplayer on one PC (no publishing)

This guide covers private testing of DarkRP Next on one Windows PC with a dedicated server and local clients. See the [QA runbook](../QA/Runbook.md) under "One-PC indexed local clients" for checks that require a second player or a real `sbox-server`.

The two scripts below run a private server and clients from one checkout. For the two-player test steps, use [Multiplayer.md](../QA/Multiplayer.md).

## 1. Compile first

`sbox-server` compiles code, not resources. Open the project in the master editor, let every resource compile, then close it. The scripts take the `*_c` files from the checkout's `Assets`.

## 2. Server

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -WorkingTree -Start
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Command "status"
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Stop
```

- `-WorkingTree` copies the files as they are on disk, including uncommitted work. Without it, `HEAD` (or `-Commit <sha>`) is staged.
- The copy is `local.drnlocalmp`. Its data goes to `<engine>/data/local/drnlocalmp/`, never to `darkrp_next`'s data folder or `.drn-data`. Delete that folder to start from empty data.
- The copy's lobby is private and hidden, the server gets a random password, and it takes three free ports from 46371.
- A resource with no compiled copy is listed in `UNCOMPILED.txt` and stops the run (`-AllowUncompiled` for a partial diagnostic run).
- `-Stop` sends `quit` and forces the process only if it is still running 60 seconds later.
- Do not pipe the `-Start` command: the server keeps the pipe open, so the caller waits until the server stops.
- `sbox-server` also listens on its game and Steam query ports. Blocking them in Windows Firewall is a system setting for the person running the session.

## 3. Clients

For a person to play (takes focus):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Instance 1 -Play
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Stop
```

- Both modes show a 1280x720 window without taking focus, never minimised. Without `-Play`, hold the editor lock with your role name (`-Role`) and leave the desktop alone for two minutes: startup stops if the foreground window changes.
- Each `-Instance` number is its own fake account (`-joinlocal`), and keeps it on rejoin. These accounts cannot be staff.
- The client is started with `+game` on the staged copy (without it: `Package local.drnlocalmp wasn't found!`), waits for the server log to report the join, and sends `connect local` once if it does not.

## What has been seen

- 2026-12-19, Steam engine: server start and one client join (`d80af58`).
- 2026-12-22, stand-in programs: `Tools/Release/Test-LocalRun.ps1` covers staging, arguments, commands, join retry and stopping. These two scripts have not yet run a real server or client on the master build; the automated (no `-Play`) mode is not covered by the test.
