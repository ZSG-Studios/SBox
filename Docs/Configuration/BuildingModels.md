# Building model policy

The dedicated host reads optional `darkrp/building-models.json` under `FileSystem.Data` when the gameplay scene initializes. Run `rp_building_models_reload` on the dedicated host after edits. See [direct prop and mounted model checks](../Property/BuildingModels.md). Use the [building limits guide](BuildingLimits.md) for legacy migration, combined quota examples and the operator worksheet.

## Before first use

This is a dedicated-server policy. Put the file in the server DATA root as `darkrp/building-models.json`. Client files, package names, previews and downloaded thumbnails do not configure or satisfy it. Confirm `Modules.Building = enabled` with `rp_settings_status` before testing new covered placement. The [module check guide](ModuleChecks.md#ownership-and-building) explains the independent Building and PropProtection checks. Native permissions, quotas and the separate [burst budget](BuildingBurst.md) still apply.

The supplied model files are policy examples, not a catalog of every usable model. Their paths must exist on the host for a placement to succeed. The overlapping example intentionally places the race wheel in both lists to demonstrate that `Blocked` wins. Copy the chosen contents to the DATA path above rather than editing the shipped documentation copy.

## Choose a policy

| File contents | Additional restriction |
| --- | --- |
| `{}` or no initial file | Keep all existing checks unchanged |
| [Block one wheel](building-models.blocked.json) | Block the race model path. Other models still need valid paths. Generated blocks cannot pass an active blocklist. |
| [Allow two and block one](building-models.example.json) | Only the smooth wheel passes this filter |
| `{"Allowed":[]}` | Deny every model covered by this filter |

Omit `Allowed` to leave the set open. When present, only listed paths qualify. `Blocked` always wins, including overlaps. Approval cannot bypass the Building switch, actor eligibility, permissions, existing model restrictions, quotas or other server checks.

Check both arrays against the [schema](building-models.schema.json). Each accepts up to 512 distinct paths of at most 256 characters. Use exact lowercase resource paths relative to the asset root, ending in `.vmdl`. Use ASCII letters, digits, underscores and hyphens separated by single dots or forward slashes. No leading separators, empty segments, traversal, backslashes, compiled suffixes, spaces, wildcards or package identifiers. The loader rejects repeated JSON keys as well. It does not verify installation.

## Compare a candidate offline

Use the released [Compare-BuildingModels.ps1](Compare-BuildingModels.ps1) with explicit local policies and canonical model paths. From the project root in PowerShell 7, compare the shipped block-only policy with the overlapping allow/block candidate:

```powershell
$d = './Docs/Configuration'
$paths = @(
    'models/construction/wheels/wheel_race.vmdl',
    'models/construction/wheels/wheel_smooth_24.vmdl',
    'models/example/bench.vmdl'
)
& "$d/Compare-BuildingModels.ps1" -Before "$d/building-models.blocked.json" `
    -Candidate "$d/building-models.example.json" -ModelPaths $paths | Format-Table
```

The expected rows are:

```text
ModelPath                                       Before       Candidate BeforeAllowed CandidateAllowed Changed
---------                                       ------       --------- ------------- ---------------- -------
models/construction/wheels/wheel_race.vmdl      Blocked      Blocked           False            False   False
models/construction/wheels/wheel_smooth_24.vmdl Unrestricted Listed             True             True    True
models/example/bench.vmdl                       Unrestricted NotListed          True            False    True
```

`Changed` compares the decision reason, not only the permission booleans. The smooth wheel changes from `Unrestricted` to `Listed` while remaining allowed by this filter. The race wheel remains blocked because `Blocked` wins in the candidate. The illustrative bench changes from unrestricted to `NotListed` because the candidate has a nonempty `Allowed` list that omits it.

### Interpret availability correctly

The smooth wheel is a **filter-supported sample** under the candidate because its exact path is listed and not blocked. This result does not load the model or prove that the asset is installed, valid for the selected tool or resolvable through a prefab hierarchy. Confirm host content separately.

The illustrative bench is **unavailable to this candidate policy** because `Candidate = NotListed` and `CandidateAllowed = False`. That means only that the additional allow list refuses the submitted path. It is not evidence that the model file is absent from the host. Conversely, a missing host asset does not become available merely because the comparer reports `Listed` or `Unrestricted`.

The script evaluates two local policy documents only. It does not read or alter `darkrp/building-models.json`, run `rp_building_models_reload`, load assets, inspect disabled descendants, resolve prefabs or query a running host. It also does not evaluate `Modules.Building`, actor eligibility, ownership, native `sandbox.limit.*` categories, the additional `MaxProps` cap or the [rolling burst budget](BuildingBurst.md). Every applicable check must still pass independently.

To apply a reviewed candidate, update the server DATA policy separately and run `rp_building_models_reload` on the isolated host. Confirm the host log, then verify actual asset resolution and placement through the documented private workflow. The offline table remains policy evidence, not live placement evidence.

## Map changes and file validity

The [first-install map-change steps](FirstInstall.md#change-maps-safely) apply `darkrp/settings.json` and one `darkrp/maps/<id>.json` override to the selected map. They do not select or validate a building model policy. `darkrp/building-models.json` is one separate server DATA file across maps. A new gameplay scene reads it during initialization. After confirming the new map and effective Building switch with `rp_settings_status`, run `rp_building_models_reload` and check its host log separately. Neither `rp_settings_preview` nor `rp_settings_doctor` proves that this policy loaded.

The shipped [block-only example](building-models.blocked.json) and [overlapping allow/block example](building-models.example.json) are valid policy documents. They are not map overrides and their wheel paths are not a claim that those assets exist on every host or map. Keep the intended policy file installed across the transition. Do not copy either example into `darkrp/maps/<id>.json`.

Use these distinctions when reviewing a candidate file. `Supported` means the policy shape is accepted; models must still exist on the host and pass every other placement check.

| Candidate or file state | Support | Effective policy or recovery behavior |
| --- | --- | --- |
| `{}` | Supported | Unrestricted extra filter. Existing Building, model, permission and quota checks still apply. |
| No file on the first load | Supported compatibility default | Same unrestricted result as `{}`. No policy file is created by this behavior. |
| `{"Allowed":[]}` with `Blocked` omitted or empty | Supported | Deny every model covered by this filter. An empty `Allowed` array is intentional deny-all policy. |
| `{"Blocked":[]}` with `Allowed` omitted | Supported | Open allow side and empty block side add no model restriction. |
| Nonempty `Allowed` with `Blocked` omitted or empty | Supported | Permit only exact canonical paths in `Allowed`. |
| `Allowed` omitted with a nonempty `Blocked` | Supported | Permit otherwise eligible models except exact canonical paths in `Blocked`, as demonstrated by the [block-only example](building-models.blocked.json). |
| Both arrays present with no overlap | Supported | Permit only `Allowed` paths. The disjoint `Blocked` entries are already outside that allow set. |
| The same canonical path appears once in each array | Supported conflict | `Blocked` wins for the shared path. The [overlapping example](building-models.example.json) therefore permits only the smooth wheel. Cross-list overlap is not a duplicate within one list. |
| File removed after a successful policy load | Supported recovery state, not a reset | Keep the previous successful policy in the current scene. Restore the file or save `{}` and reload to clear the filter. |
| Empty text, JSON `null`, a non-object root, an unknown or repeated field, a non-array list, too many paths, a duplicate within one array or a noncanonical path | Unsupported | Reject the candidate. On first load, covered creation pauses. On a later reload, keep the previous successful policy. |

Schema-valid paths can still name missing or unavailable resources because validation does not inspect installed assets. Treat that as host content availability, not as proof that the JSON example is malformed.

## Load and recover

A missing first file leaves the filter unrestricted. A malformed or unreadable first file pauses covered creation until a successful reload. If the host reports `Keeping the previous building model policy.`, the last successful rules still apply.

| Warning for `darkrp/building-models.json` | Operator action |
| --- | --- |
| `Cannot read` | Verify server read access to the DATA file and directory. |
| `Invalid` | Check JSON syntax, array sizes and canonical paths locally. Check duplicates within each array. An overlap between lists is valid and the block wins. The warning omits submitted paths and exception text. |
| `Missing` | Restore the previous file or save `{}` to clear this filter. Deleting a loaded file keeps the previous rules in this scene. An empty `Allowed` array denies all covered models. |

Run `rp_building_models_reload` and confirm `Building model restrictions loaded.` or `Building model filter unrestricted.` Keep the intended file across restarts. Existing props are unaffected. Check the [burst budget](BuildingBurst.md) separately. Both policies must load successfully before covered creation can proceed.

## What the host checks

Direct props, including placement through `SpawnAt`, and mounted models must finish loading before creation. Retry incomplete mounts after loading. With restrictions active the host requires a valid resolved model and compares its exact `Model.ResourcePath`. Package names and previews do not count. A missing model or noncanonical path fails even with only a blocklist. An unrestricted mount can still use its existing placeholder.

### Dedicated world prefabs

Entity placement, mounted prefab placement and the entity spawner component share [one server placement path](../../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Hierarchy.Server.cs). Manual, timed and host signal attempts use the same model policy. The host resolves the actual prefab scene before reserving one [burst slot](BuildingBurst.md#count-the-operation) and checking the hierarchy against separate object quotas. A preview model cannot establish approval.

With restrictions active, the host checks every Prop model in the resolved hierarchy, including disabled children. A blocked model, missing component, nested prefab instance or procedural BuilderProp rejects that placement. The host rechecks the disabled clone after configuration and through publication and quota settlement. A clean model check alone cannot guarantee creation. See [component ownership and timers](BuildingBurst.md#component-ownership-and-timers) before diagnosing a silent timer as a model rejection.

### Duplicator pastes

The dedicated duplicator inspects serialized objects before reservation and checks live Prop models during creation. With restrictions active it rejects embedded prefab references that could introduce unchecked overrides. This differs from placing a resolved world prefab directly. Neither path filters downloads or previews.

### Wheel placement

The dedicated host checks the [wheel prefab and staged clone](../../Code/Roleplay/Modules/PropProtection/Server/Building/WheelTool.Placement.Server.cs), including disabled children. A wheel requires a renderer. Every ModelRenderer and ModelCollider must reference a valid model that passes the active filter. Ordinary Prop checks also apply.

A new wheel and its joint anchor share one [burst unit](BuildingBurst.md#count-the-operation). The hierarchy must also fit the native wheel and constraint limits. The selected target must stay accessible. An authorized settings change on an existing wheel uses no placement capacity and adds no undo entry. Holding Run while placing forces a new wheel and all creation checks apply.

### Generated blocks

Dedicated [catalog placement](../../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Builder.Server.cs), builder tool placement and [BuilderProp.Spawn and Create](../../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.BuilderApi.Server.cs) require Building, an eligible player, a free builder block and one burst slot. Generated geometry has no stable model path. These paths reject placement under an allowlist or a nonempty blocklist, including the wheel examples. A successful model reset with `{}` removes that restriction while preserving independent checks.

## Dedicated construction tools

All eight tools check `Modules.Building` for **new objects**, including forced placements. The host also checks the current actor, target access, native permissions, models, [burst capacity](BuildingBurst.md#count-the-operation) and applicable quotas. A preview or input effect cannot confirm success.

| Tool | New placement | Existing object |
| --- | --- | --- |
| Wheel | One root including its joint anchor | Authorized settings changes can retain the wheel. |
| Button | One root, with a constraint slot even without a weld | Mode changes can retain the original model. A model swap requires Building and model approval. |
| Camera and Hoverball | Each spawn creates one root | A spawn request always uses creation checks. |
| Emitter and Thruster | One root each, with separate effect checks | An authorized primary edit can update the existing device. |
| Balloon and Light | One root loose, two with a separately published rope anchor | Authorized primary edits require continued access to the device and any affected rope endpoint. |

Turning Building off leaves supported settings edits available without new placement quota or burst charges. Existing access checks still apply. Removal, undo, grant revocation and cleanup remain separate from creation. Re-enabling Building does not refill spent capacity. Model policy does not continuously monitor later changes to arbitrary renderers.

See [Protection's placement guide](../Property/BuildingModels.md) for the per-tool checks and rollback cases. Isolated checks cover these integrations. Private local native physics, delayed cleanup, second-client visibility and clean-client loading still need verification on this PC.

## LOCAL-ONLY verification boundary

The remaining native steps are pending requirements, not authorization to start a host. MAIN must first confirm network containment, two indexed local clients on this PC and distinct disposable DATA roots, and retains editor control. Use disposable local profiles and keep bundles and evidence private. Do not use an advertised server, external testing environment or external account. Do not publish the project or make a release claim from these checks.

Record simulated, paused-editor and native observations separately. In this guide, object `publication` means the staged `NetworkSpawn` boundary visible to connected clients. It does not mean publishing the game or opening a public server.

## Dedicated verification

1. Load the [overlapping wheel example](building-models.example.json) with `rp_building_models_reload`. Use the exact resource paths in the example. The smooth model path passes the filter if available on the host. The race model appears in both arrays and must fail. The [Turbine prefab](../../Assets/entities/wheel/construction/turbine.prefab) references the race path. The basic wheel uses a different path and is absent from this allowlist. Reset with `{}` before testing it separately. Repeat the overlapping-list check through direct placement and a mount.
2. Put the race wheel on a disabled child of an otherwise allowed prefab, then on the second Prop component of one object. Each placement should fail before cloning. Try the same denied model in a mixed paste and expect the entire paste to fail.
3. Replace the blocked model with the smooth wheel. Test with sufficient quota, then too little for the full hierarchy. Check [last-slot and rollback cases](BuildingBurst.md#dedicated-verification) with the second indexed local client as observer. Real asset paths, timer scheduling and client visibility remain unverified until the private local native check runs.

### Verify the wheel tool

**Simulation evidence.** Protection reported isolated checks for renderer and collider denial, constraint limits, concurrent placement at the last wheel slot, failed network publication, cleanup, retry and editing at capacity. These checks used scene and joint doubles. Private local native physics, preview alignment, delayed destruction and visibility to the second indexed client remain open.

**Private local checks still to run.** After MAIN satisfies the LOCAL-ONLY boundary above, use a disposable test scene with the two indexed clients, an accessible attachment target and spare quota. Save the effective Building setting, model and burst files and native limits first. Keep unrelated restrictions constant and restore the disposable local files afterward.

1. With Building enabled, set `darkrp/building-models.json` to `{"Blocked":["models/citizen_props/wheel01.vmdl"]}` and run `rp_building_models_reload`. Select the [basic wheel](../../Assets/entities/wheel/basic.wdef) and try new placement. Expect no wheel, joint, undo entry or charge. The [basic prefab](../../Assets/entities/wheel/basic.prefab) uses that path for both components. To isolate each check, QA should use separate fixtures with only the renderer blocked, then only the collider blocked, including a disabled child. Both attempts must fail.
2. Clear the test block with `{}`, reload models and verify the unrestricted message. With spare constraint and burst capacity, leave one wheel slot under `sandbox.limit.wheels`. Place one wheel. Expect one undo entry and one burst charge. Another new wheel must fail. Change speed on the existing wheel without holding Run. Expect the authorized edit to succeed without another object, undo entry or burst charge.
3. Raise the wheel limit to leave one free slot, keep the existing wheel and let old charges expire. Test `sandbox.limit.constraints` at capacity separately. Expect new placement to fail without consuming the wheel slot. Restore room, then set `Modules.Building` to `false` on the selected map, run `rp_settings_reload` and confirm with `rp_settings_status`. An authorized edit should still work. Hold Run to force new placement and expect denial. Verify a player without target access cannot edit.
4. Restore Building for the test and verify its effective value. With one free wheel slot, QA should try a nested wheel placement during publication. It must lose the last slot to the pending wheel. Then refuse the outer publication. Expect no surviving wheel or anchor and no extra undo entry. Check the original target, attachments and ownership on both clients. Retry immediately with the same available budget. Expect one successful placement and one undo entry.
5. Restore saved limits and policies. Apply the settings, model and burst files with `rp_settings_reload`, `rp_building_models_reload` and `rp_building_burst_reload` respectively. For initially absent optional files, load `{}` before removing the test files. Existing charges keep their original expiry.
