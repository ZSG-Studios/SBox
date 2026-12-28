# Hosting a DarkRP Next server

For server owners. DarkRP Next runs only on a **dedicated server**: players can't host a city from the game menu, and the city never moves to another player when the host leaves. You run the server from a private bundle on your own machine; players join with the public client package (once one exists, see [What players download](#what-players-download)).

Owner: Platform & Release. Day-to-day operations (backups, restore, rollback, install checks, performance) are in [Docs/Operations](../Operations/README.md); every setting is in [Docs/Configuration](../Configuration/README.md).

## What you need

- Windows with the **s&box dedicated server** (`sbox-server.exe`) installed in its own folder. Don't run the server out of your own Steam game folder.
- The **DarkRP Next files**: either a copy of the source from GitHub (below), or a dedicated bundle made by release staff.
- For a bundle: **s&box** installed from Steam on a PC you can reach, to take Sandbox's models and sounds from (see [From a bundle](#from-a-bundle)).
- A **Steam game server token**, always the same one for this server (see [Start the server](#3-start-the-server)).
- git and an internet connection. The server downloads the map and the car models (cloud packages by danduw).
- Windows PowerShell 5.1 (built into Windows) for the operator scripts.

**Engine version.** DarkRP Next is developed and tested on a build of Facepunch's `master` branch. It has not been checked against the released dedicated server, so confirm your server starts and a player joins before you announce it.

The bundle contains the full server source: you can read everything you host. **Never upload the bundle folder anywhere** (Workshop, a public repository, a file share). It holds the server-side implementation that the public package leaves out on purpose.

## 1. Get the files

### From GitHub

The repository does not carry Sandbox's files or Buildkit's tools. Clone it, then fetch them:

```powershell
git clone https://github.com/ZSG-Studios/DarkRP-Next.git D:/servers/darkrp_next
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:/servers/darkrp_next/Tools/Sandbox/Setup.ps1
```

Setup takes the versions named in `Tools/Sandbox/sandbox.lock` and `addons.lock` and checks every file. Then open `darkrp_next.sbproj`
in the s&box editor once and let it compile the assets: `sbox-server` cannot do that.

This path has not been tried on a second PC.

### From a bundle

Release staff make the bundle with `Tools/Release/Test-DedicatedBundle.ps1`, which stages it from a commit, builds it and checks it (see [Releasing a bundle](#releasing-a-bundle)). Copy the staged folder to your server, for example `D:/servers/darkrp_next`.

The bundle holds no Sandbox files. Fetch them into it from your own s&box, once after unpacking and again after each new bundle:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:/servers/darkrp_next/Tools/Ops/Get-SandboxAssets.ps1 -Into Cloud
```

It finds s&box in your Steam libraries (or pass `-SandboxFolder <s&box>/addons/sandbox`), only reads it, and writes the files
that are missing into `.sbox/cloud` in the server folder. The server reads them there and never sends them: players load
Sandbox from their own s&box. A warning that files differ means your s&box is another version than the release was built with.
If the folder was filled the older way (files in `Assets`), unpack the bundle into an empty folder first.

The server also mounts Sandbox's content from its s&box installation when it starts. If Sandbox or these files are missing,
it says in its log what is wrong and closes. A server installed with SteamCMD has not been tried.

The fallback, a server that sends Sandbox's files to players, needs a bundle made with
`Test-DedicatedBundle.ps1 -ServeSandboxFiles`, then `-Into Assets` on the fetch and on the check below.

Then check the folder in place. The same check works on a GitHub copy:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:/servers/darkrp_next/Tools/Ops/Test-DrnInstall.ps1 -InstallRoot "D:/servers/darkrp_next" -EngineDir "D:/sbox-server"
```

Exit code 0 means the game files, scenes and engine are where they should be ([InstallCheck.md](../Operations/InstallCheck.md)).

## 2. Configure the city

The server reads operator configuration from its data folder, `FileSystem.Data`, which for this game is normally `data/local/darkrp_next` inside the s&box server folder (`data/zsg/darkrp_next` once the project is named `zsg.darkrp_next`, see [What players download](#what-players-download)) (the [two folders](../Operations/README.md#the-two-folders-every-script-asks-for)). Settings live in its `darkrp/` subfolder.

1. Read [FirstInstall.md](../Configuration/FirstInstall.md) and rehearse your city offline with `Preview-FirstInstall.ps1`. Nothing there starts the game or writes server data.
2. Copy the files you want to change from `Docs/Configuration` (each has a `*.schema.json` and one or more `*.example.json`) into `darkrp/` under their documented names, then edit them. Anything you leave out uses the shipped defaults.
3. Check your files before starting:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:/servers/darkrp_next/Tools/Ops/Test-DrnInstall.ps1 -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next"
```

Every `darkrp/<name>.json` with a matching schema is checked against it. The server's own load is still the final word: watch the console for warnings on start, and use `rp_settings_status` from the host console.

## 3. Start the server

Start `sbox-server.exe` with the full path to the project file, extension included:

```powershell
D:/sbox-server/sbox-server.exe +game "D:/servers/darkrp_next/darkrp_next.sbproj" +hostname "My DarkRP Next City"
```

This is the s&box dedicated server's form for a local project ([s&box: running local projects](https://sbox.game/dev/doc/networking/dedicated-servers/running-local-projects)). The launch map comes from the project (`thieves.rpdowntown3t` by default) and your [map settings](../Configuration/README.md). Other engine switches (`+port`, `+net_query_port`, `+net_game_server_token`) are in the [s&box dedicated server guide](https://sbox.game/dev/doc/networking/dedicated-servers), which also covers installing the server with SteamCMD and making the Steam client libraries available to it. DarkRP Next adds no switches of its own.

**Use a fixed Steam server token** (`+net_game_server_token <your token>`). Players keep the files your server sends them, filed
under its Steam ID. Without a token the server most likely gets a new ID at every start, and every player downloads them
again after each restart. The token is a secret: don't publish it or share it in logs.

**Sandbox's files are not downloaded from your server.** A player's game loads them from its own s&box. The first join still downloads
our own files from your server, the cars and the few small Facepunch packages Sandbox itself uses. This was tested on one PC with a development
build of the engine; a really published package and the released engine have not been tried. Players and server need the same
s&box release.

**Running the published package itself as a server isn't supported.** It has no server code and would load Sandbox's own
code beside ours, so it closes by itself (not yet seen with a published package). Host from the bundle. A GitHub copy keeps
Sandbox's files in `Assets`, so that server sends them to players.

**The bundle needs compiled resources.** `sbox-server` compiles code but not resources (scenes, materials, models). A bundle without its `*_c` files stops on start with `Couldn't find 'scenes/minimal.scene'` and `Failed to load startup scene`. A bundle that passed its release checks already carries them. If you change assets, open the bundle's project in the s&box editor and let it finish compiling before you copy it to the server. (Tested on one PC: [LocalMultiplayer.md](LocalMultiplayer.md).)

Server-side code only runs from a **local project**: that's why you host from the bundle and not from a published package. On start the server compiles `Code` twice: a client build without the server files, and a server build with `SERVER` defined. `*.Server.cs` files and `#if SERVER` blocks exist only in the server build. Players' clients download missing assets and the shared client code from your server.

To let players in, run `status` in the server console to read the lobby ID; players join with `connect <lobby id>`. Connections go through Steam's relay, so your server's IP address isn't shown.

What the project fixes for you, so there's nothing to configure:

| Setting | Value | Where |
|---|---|---|
| Launch mode | `DedicatedServerOnly`: no hosting from the game menu | `darkrp_next.sbproj` |
| Players | up to 64 | `darkrp_next.sbproj` (`MaxPlayers`) |
| Tick rate | 50 | `darkrp_next.sbproj` |
| Host leaves | the session ends; no host migration | `ProjectSettings/Networking.config` (`DestroyLobbyWhenHostLeaves`, `AutoSwitchToBestHost: false`) |
| Client object spawning | off: clients can't spawn or refresh networked objects directly | `ProjectSettings/Networking.config` |

Players who join before the server has loaded their profile can't spawn: every spawn, including forced ones, waits for a ready profile.

## 4. Run it day to day

| Task | Guide |
|---|---|
| Nightly backups, restore | [Backup.md](../Operations/Backup.md) |
| Update to a new bundle, and undo it | [Rollback.md](../Operations/Rollback.md), [LoadAndUpgrade.md](../Operations/LoadAndUpgrade.md) |
| Performance budgets, 64-player load | [Performance.md](../Operations/Performance.md) |
| Host console commands | [OperatorCommands.md](../Configuration/OperatorCommands.md) |
| Staff roles | [ModerationRoles.md](../Configuration/ModerationRoles.md) |

**After every s&box release:** players and server get the new Sandbox with it. Release staff run
`Tools/Sandbox/Compare-Installed.ps1` in a source checkout (the bundle does not carry it) before players get the update, and
publish a new release if it names something that no longer fits. Then run `Get-SandboxAssets.ps1` again.

**Updating:** stop the server, make a rollback point, replace the bundle folder with the new one (keep the data folder), run
the install check, start. A GitHub copy updates with `git pull`, then `Setup.ps1`, then one compile in the editor. This
release changes the save format: the older version refuses the new saves. Always stop the server before backing up or restoring: the scripts refuse otherwise.

## Addons

Buildkit's tools are part of the game: a server needs no Workshop items for them.

Workshop addons for DarkRP Next name the game as their parent (`ParentPackage`) and carry content only: job definitions, noticeboards, property groups and similar resources, plus client scripts. Their authoring guide is [Docs/Addons](../Addons/README.md).

Source modules (C# such as the examples in `Examples/Addons/Compiled`) are not Workshop content: you compile them into your own bundle's `Code` before starting the server. Keep their `.Server.cs` suffix so they stay out of anything players receive.

## What players download

Players get the public game package: the client code archive (`.bin/darkrp_next.cll`), assets, localization and project settings. It has no server source and no server archive: `*.Server.cs` files and `#if SERVER` blocks are stripped to empty stubs, and the engine's publisher never puts a `.server.cll` in a Workshop item. `Tools/Release/Test-ClientArtifact.ps1` proves this for every build; `Tools/Release/Invoke-PackageDryRun.ps1` lays out the whole package locally ([latest report](../Team/evidence/platform/package-dryrun.md)).

**Names must line up.** The public game on Steam is `zsg.darkrp_next` (development build: `zsg.darkrp_next_dev`). The
repository's project is `local.darkrp_next`, which players of the public game cannot join. Before starting a public server,
change `"Org": "local"` to `"Org": "zsg"` in your copy's `darkrp_next.sbproj`; for the development build also set
`"Ident"` to `darkrp_next_dev`. Your data folder follows that name, so move existing data with it. Addons must name the
same `ParentPackage`. Joining such a server from the Steam game has not been tried.

Release staff check a bundle for a name with `Test-DedicatedBundle.ps1 -ReleaseId zsg.darkrp_next -Rehearse`, which
writes the name into the staged copy only.

## Releasing a bundle

For release staff, on a development checkout. Everything is local; nothing is uploaded or started.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-DedicatedBundle.ps1 -Keep
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-ClientArtifact.ps1 -Mutant -SelfTest
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Invoke-PackageDryRun.ps1
```

All release scripts run in Windows PowerShell 5.1; PowerShell 7 is never needed. They use the local master engine and refuse a Steam path, and they take compiled resources from the checkout's `Assets`, so compile the project in the editor first. `Test-DedicatedBundle.ps1` stages the committed `HEAD` (never uncommitted work), adds the Sandbox and tool folders, into `.data_drn\runs\platform\bundle\stage\`, then checks contents, that nothing private is in it, release IDs, the client and server build, the client artifact, and the Ops install check with every shipped example configuration. The large folder is deleted after a pass unless you give `-Keep`; hand it out only when all checks pass. Publishing the public package is a separate, human decision; see [StandaloneExport.md](StandaloneExport.md) for the standalone milestone.
