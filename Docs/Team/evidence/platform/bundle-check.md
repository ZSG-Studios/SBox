# Dedicated bundle check (local only, nothing uploaded or started)

Run 2026-12-18 by `Tools/Release/Test-DedicatedBundle.ps1` on HEAD `373918823604`. Stage: `%TEMP%\drn-platform\bundle\373918823604\` (6560 files in MANIFEST.sha256).

```
PASS  contents: game files, scenes, 50 schemas, 65 examples, hosting guide, ops docs and install check present
PASS  nothing private: no data, VCS, build output, keys or secrets in the stage
PASS  release IDs: game local.darkrp_next dedicated-only without source files; 15 addon manifests parent local.darkrp_next
PASS  build: client succeeded: 0 errors, 37 warnings (+1 inherited, not counted), 193 .razor files through Sandbox.Razor; server succeeded: 0 errors, 36 warnings (+1 inherited, not counted), 193 .razor files through Sandbox.Razor
PASS  client artifact: PASSED: no server files, names or strings in the client assembly or code archive
PASS  install check: Tools/Ops/Test-DrnInstall.ps1 passed on the bundle with 46 shipped examples checked against their schemas
```

Negative check: `-ReleaseId exampleorg.darkrp_next -SkipBuild` FAILS release IDs as expected (game and all 15 addons are still `local`).

An earlier run on b5ce207 failed the build: `DrnHelpPage.razor` used `DrnControl.Messages` one commit before Settings added it (b7431f3). Fixed by that next commit; shows the check catches a broken HEAD.

## Compiled resources (R-81), 2026-12-19

`sbox-server` compiles code but not resources. A bundle without `*_c` files stops on start with `Couldn't find 'scenes/minimal.scene'` (seen on a local `sbox-server`, [LocalMultiplayer.md](../../../Release/LocalMultiplayer.md)). The check now copies the compiled resources in from `-CompiledAssets` (default: the editor snapshot) and fails if a scene named in the `.sbproj` has no `_c`. It also lists every resource that has no compiled copy in `UNCOMPILED.txt` in the stage.

Run on HEAD `5129378346db` (full) and `b9f2707a1741` (`-SkipBuild`):

```
PASS  contents: game files, scenes compiled (1474 resources from %TEMP%\drn-editor-snapshot\shared\Assets), 49 schemas, 65 examples, hosting guide, ops docs and install check present
PASS  nothing private / release IDs / install check (45 examples)
PASS  build: client and server succeeded, 0 errors
PASS  client artifact: PASSED
```

Negative: `-CompiledAssets <empty folder> -SkipBuild` FAILS contents, because `drn_startup.scene_c`, `minimal.scene_c` and `drn_system.scene_c` are missing.

`UNCOMPILED.txt` on b9f2707 lists 81 resources with no compiled copy in the editor snapshot. 24 of them are DarkRP Next's own:
- ATM, store and vehicle models;
- `materials/drn/window/*`;
- six NPC outfit prefabs: dispatcher, mechanic, paramedic, resident, taxi_driver and teller.

The local server's "prefab … missing" lines for the mechanic and teller outfits come from this, not from missing files. An editor turn that compiles them closes it.

### Strict compiled resources (Release Audit, 2026-12-19)

Release Audit traced the property and outfit "missing" lines to partial compile output: an editor was stopped mid-compile, so `bldg_p373.drnprop` (and earlier `bldg_001`) had no `_c`. Both scripts now use `Tools/Release/CompiledResources.ps1`:
- a `_c` is taken only when the compile folder's own source is byte-identical to HEAD's;
- any committed resource without one is a failure: the bundle check fails contents, and `Start-LocalServer.ps1` refuses to start;
- `-AllowUncompiled` is for diagnostics only.

On HEAD `8e28c85287ef` with `-SkipBuild`, contents FAILS: 81 committed resources have no matching compiled copy (first: `darkrp/property/downtown/bldg_p373.drnprop`). With `-AllowUncompiled` it passes as PARTIAL. 1297 compiled copies match HEAD. One complete compile in an editor turn closes the gap (LocalMultiplayer.md, "One complete compile").

File times and the `_c` REDI input CRC were tried as freshness tests and dropped:
- snapshots rewrite source files without recompiling them, so times move;
- the CRC is not a plain CRC32 of the source.
