# Hosting a DarkRP Next server

For server owners. DarkRP Next runs only on a **dedicated server**: players can't host a city from the game menu, and the city never moves to another player when the host leaves. You run the server from a private bundle on your own machine; players join with the public client package (once one exists, see [What players download](#what-players-download)).

Owner: Platform & Release. Day-to-day operations (backups, restore, rollback, install checks, performance) are in [Docs/Operations](../Operations/README.md); every setting is in [Docs/Configuration](../Configuration/README.md).

## What you need

- Windows with the **s&box dedicated server** (`sbox-server.exe`) installed in its own folder. Don't run the server out of your own Steam game folder.
- The **DarkRP Next dedicated bundle**: a folder with `darkrp_next.sbproj`, `Code`, `Assets`, `Localization`, `ProjectSettings`, plus the operator kit `Docs/Release`, `Docs/Configuration`, `Docs/Operations` and `Tools/Ops`. `BUNDLE.txt` at its top names the commit it came from and the checks it passed; `MANIFEST.sha256` lists every file.
- Windows PowerShell 5.1 (built into Windows) for the operator scripts.

The bundle contains the full server source: you can read everything you host. **Never upload the bundle folder anywhere** (Workshop, a public repository, a file share). It holds the server-side implementation that the public package leaves out on purpose.

## 1. Get and check the bundle

Release staff make the bundle with `Tools/Release/Test-DedicatedBundle.ps1`, which stages it from a commit, builds it and checks it (see [Releasing a bundle](#releasing-a-bundle)). Copy the staged folder to your server, for example `D:/servers/darkrp_next`, then check it in place:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:/servers/darkrp_next/Tools/Ops/Test-DrnInstall.ps1 -InstallRoot "D:/servers/darkrp_next" -EngineDir "D:/sbox-server"
```

Exit code 0 means the game files, scenes and engine are where they should be ([InstallCheck.md](../Operations/InstallCheck.md)).

## 2. Configure the city

The server reads operator configuration from its data folder, `FileSystem.Data`, which for this game is normally `data/local/darkrp_next` inside the s&box server folder (the [two folders](../Operations/README.md#the-two-folders-every-script-asks-for)). Settings live in its `darkrp/` subfolder.

1. Read [FirstInstall.md](../Configuration/FirstInstall.md) and rehearse your city offline with `Preview-FirstInstall.ps1`. Nothing there starts the game or writes server data.
2. Copy the files you want to change from `Docs/Configuration` (each has a `*.schema.json` and one or more `*.example.json`) into `darkrp/` under their documented names, then edit them. Anything you leave out uses the shipped defaults.
3. Check your files before starting:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:/servers/darkrp_next/Tools/Ops/Test-DrnInstall.ps1 -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next"
```

Every `darkrp/<name>.json` with a matching schema is checked against it. The server's own load is still the final word: watch the console for warnings on start, and use `rp_settings_status` from the host console.

## 3. Start the server

Start `sbox-server.exe` with the full path to the bundle's project file, extension included:

```powershell
D:/sbox-server/sbox-server.exe +game "D:/servers/darkrp_next/darkrp_next.sbproj" +hostname "My DarkRP Next City"
```

This is the s&box dedicated server's form for a local project ([s&box: running local projects](https://sbox.game/dev/doc/networking/dedicated-servers/running-local-projects)). The launch map comes from the project (`thieves.rpdowntown3t` by default) and your [map settings](../Configuration/README.md). Other engine switches (`+port`, `+net_query_port`, `+net_game_server_token`) are in the [s&box dedicated server guide](https://sbox.game/dev/doc/networking/dedicated-servers), which also covers installing the server with SteamCMD and making the Steam client libraries available to it. DarkRP Next adds no switches of its own.

**The bundle needs compiled resources.** `sbox-server` compiles code but not resources (scenes, materials, models). A bundle without its `*_c` files stops on start with `Couldn't find 'scenes/minimal.scene'` and `Failed to load startup scene`. Open the bundle's project once in the s&box editor, which compiles them, before you copy it to the server. (Tested on one PC: [LocalMultiplayer.md](LocalMultiplayer.md).)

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

**Updating:** stop the server, make a rollback point, replace the bundle folder with the new one (keep the data folder), run the install check, start. Always stop the server before backing up or restoring: the scripts refuse otherwise.

## Addons

Workshop addons for DarkRP Next name the game as their parent (`ParentPackage`) and carry content only: job definitions, noticeboards, property groups and similar resources, plus client scripts. Their authoring guide is [Docs/Addons](../Addons/README.md).

Source modules (C# such as the examples in `Examples/Addons/Compiled`) are not Workshop content: you compile them into your own bundle's `Code` before starting the server. Keep their `.Server.cs` suffix so they stay out of anything players receive.

## What players download

Players get the public game package: the client code archive (`.bin/darkrp_next.cll`), assets, localization and project settings. It has no server source and no server archive: `*.Server.cs` files and `#if SERVER` blocks are stripped to empty stubs, and the engine's publisher never puts a `.server.cll` in a Workshop item. `Tools/Release/Test-ClientArtifact.ps1` proves this for every build; `Tools/Release/Invoke-PackageDryRun.ps1` lays out the whole package locally ([latest report](../Team/evidence/platform/package-dryrun.md)).

**Release IDs must line up.** The public game package, your server's bundle and every addon's `ParentPackage` must use the same `org.ident`. Today all of them are `local.darkrp_next`: no public release ID has been chosen and nothing has been published, so for now only clients on the same development setup can join. When a release ID is chosen, `Test-DedicatedBundle.ps1 -ReleaseId <org.ident>` checks the alignment.

## Releasing a bundle

For release staff, on a development checkout. Everything is local; nothing is uploaded or started.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-DedicatedBundle.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-ClientArtifact.ps1 -Mutant -SelfTest
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Invoke-PackageDryRun.ps1
```

All release scripts run in Windows PowerShell 5.1; PowerShell 7 is never needed. `Test-DedicatedBundle.ps1` stages the committed `HEAD` (never uncommitted work) into `%TEMP%\drn-platform\bundle\<commit>\`, then checks contents, that nothing private is in it, release IDs, the client and server build, the client artifact, and the Ops install check with every shipped example configuration. Hand out that folder only when all checks pass. Publishing the public package is a separate, human decision; see [StandaloneExport.md](StandaloneExport.md) for the standalone milestone.
