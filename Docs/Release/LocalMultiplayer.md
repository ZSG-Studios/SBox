# Local multiplayer on one PC (no publishing)

How to run DarkRP Next with a real dedicated server and real clients on one Windows PC, with nothing uploaded. This is for the rows that need a second player or a real `sbox-server` (QA's indexed lane, [Runbook](../QA/Runbook.md) "One-PC indexed local clients").

Status (2026-12-19, Platform & Release):

| Step | State | Evidence |
|---|---|---|
| Dedicated server from the Steam install on a staged HEAD copy | **works** | `game.load success`, map, Downtown openings, parties and treasury loaded; loopback listener on `127.0.0.1:<port>` |
| One complete compile output (every committed resource has a matching `_c`) | **done** (R2a, 2026-12-19): the editor's project load on the 9f5b5e0 snapshot compiled the rest; 0 gaps, 1386 compiled copies match HEAD d80af58 | `Start-LocalServer.ps1`, no gaps listed |
| Server on the complete compile | **works**, cleaner: no "prefab … missing", no "Property refresh rejected", `[drn.business] 7 businesses loaded`. New: `[drn.medical] tick failed: Value cannot be null. (Parameter 'source')` every tick (sent to Medical) | `%TEMP%\drn-platform\localmp\d80af584caf6\server.out` |
| One client joining with `-joinlocal` | not tried yet: the R2a turn ended early because free memory fell under 4 GB (0.6 GB) while the editor loaded (7.5 GB private) | — |
| Two clients at once | not tried yet | — |

## 1. Server

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Start
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Stop
```

What `Start-LocalServer.ps1` does:

1. Copies HEAD (`git archive`; uncommitted edits never enter) to `%TEMP%\drn-platform\localmp\<commit>`.
2. Renames the copy's project to `local.drnlocalmp`. The server's data then goes to `<engine>/data/local/drnlocalmp/`, never to `darkrp_next`'s data folder or `.drn-data`. Delete that folder to start from empty data.
3. Makes the copy's dedicated lobby private and hidden (one line in the copy's `DrnHostLobby.cs`; the repo is unchanged).
4. Adds compiled resources (`*_c`) from one editor compile output (`%TEMP%\drn-editor-snapshot\shared\Assets`, or `-CompiledAssets <folder>`). A `_c` is used only if that folder's own source is byte-identical to HEAD's (`Tools/Release/CompiledResources.ps1`). If any committed resource has none, the script lists them in `UNCOMPILED.txt` and **refuses to start**. `-AllowUncompiled` starts anyway, for a partial diagnostic run only.
5. With `-Start`: runs `sbox-server.exe +game "<copy>\drnlocalmp.sbproj" +net_allow_local 1 +net_local_port 45333 +hostname drn-localmp` with no window, waits for `game.load success`, and prints the listening ports. Logs: `server.out` and `server.err` in the copy. `-Stop` stops only the server it started (pid plus start time are checked).

Things found on the way:

- **Compiled resources are required.** `*_c` files are gitignored, and `sbox-server` does not compile resources. A plain git copy fails with `Couldn't find 'scenes/minimal.scene'` and `Failed to load startup scene`. They come from an editor that has opened the project. Operator bundles need the same: see "Open items".
- Run `-Start` on its own, not into a pipe (`| select …`): the server keeps the pipe open, so the caller waits until the server stops.
- First start takes about 40 s (code compile 5 s, resources and cloud textures 20 s, scene 16 s).
- `sbox-server` also opens Steam's query port (`0.0.0.0:27016`) and a UDP port, as any dedicated server does. The game's ident is `local.drnlocalmp`, so nobody else can load it. If you want the PC fully contained, block `sbox-server.exe` inbound in Windows Firewall for the run. That is a system setting, so it stays with the person running the session.
- **Partial compile output misleads.** An editor stopped mid-compile leaves some `_c` files missing. A server built on that logs things like "Property refresh rejected … No property group for marker" (a `.drnprop` with no `_c`) or "prefab … missing" (an outfit prefab with no `_c`), and the marker named changes between runs (Release Audit, 2026-12-19). That is why gaps now stop the run.

### One complete compile

**Planned, not yet run** (it needs an editor turn). In an editor turn on the snapshot (lock held, `Tools/EditorSnapshot.ps1 -Role <role> -Launch`), use sbox-cli's `run_csharp` on that editor to force-compile every local asset once, then wait for the editor's compile queue to empty:

```csharp
foreach ( var a in Editor.AssetSystem.All.Where( a => !a.IsCloud && a.AbsolutePath != null
	&& a.AbsolutePath.Replace( '\\', '/' ).Contains( "/drn-editor-snapshot/" ) ) )
	a.Compile( true );
```

`Asset.Compile(bool full)` is the editor's "forcibly recompile" (`Sandbox.Tools.xml`). Then run `Start-LocalServer.ps1` again; it should list no gaps.

## 2. Clients

The s&box documentation and QA's runbook give the client side:

| Process | Arguments |
|---|---|
| Server | `+net_allow_local 1 +net_local_port P` (above) |
| Client A | `sbox.exe -joinlocal +instanceid 1 +net_local_port P` |
| Client B | `sbox.exe -joinlocal +instanceid 2 +net_local_port P` |

What the engine does with these (read from `Sandbox.Engine.dll`, s&box 26.12.18):

- `-joinlocal` sets `Application.IsJoinLocal`. When start-up finishes, the client runs `connect local` itself, which joins the loopback socket on `127.0.0.1:<net_local_port>`.
- With `-joinlocal`, `Steam.InitializeClient` gives the client a **fake Steam ID**: the engine's base fake ID plus `+instanceid`, with a random persona name. So each index is its own DarkRP account, and the same index gets the same account on rejoin. These IDs are not real Steam accounts, and staff membership refuses them (CFG-198), so staff-only checks stay out of this lane.
- If the host leaves, a `-joinlocal` client leaves too: there is no host migration.

From a client that is already open, `connect local` joins the same loopback server. In the editor, the header's network icon has "Join via new instance", which starts a second instance and joins the editor's session.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Instance 1
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Stop
```

`Start-LocalClient.ps1` adds `-mcp`, so `sbox-cli --connect <pid>` can drive the client. It refuses unless the editor lock holds your role name (`-Role`, default `platform`). `-Stop` stops only the clients it started.

Team rules for clients: they are rendered windows, so a run needs the editor lock (`.drn-editor.lock`). Start them minimised and never focused, the same way `Tools/EditorSnapshot.ps1 -Launch` does. Drive them only with `sbox-cli --connect <pid>`.

## Open items

- Client join not yet seen (needs an editor-lock turn).
- One complete compile on the snapshot: needs an editor turn. Until then 81 committed resources have no matching `_c`, so `Start-LocalServer.ps1` and `Test-DedicatedBundle.ps1` both fail (R-81).
- Server log on HEAD 0050d1d / 02e92a9 (sent to the Coordinator for the owners): `Businesses unavailable: Object reference not set to an instance of an object`; NPC outfit prefabs `prefabs/drn/npc/outfit_mechanic.prefab` and `outfit_teller.prefab` missing, retried every 10 s.
