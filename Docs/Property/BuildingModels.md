# Dedicated building model checks

The dedicated host applies the optional model policy to direct props, mounted models, duplicator batches, world entity prefabs, wheel, button, camera, emitter, hoverball, thruster, balloon and light placement, and builder placement (catalog, tool and public API) through the paths listed below. Existing props are unaffected. A successful model check cannot override a cancelled spawn, missing player, disabled Building module, permissions, quotas or other restrictions.

## Operator workflow

Use `FileSystem.Data/darkrp/building-models.json`. The current [configuration reference](../Configuration/BuildingModels.md) supplies the schema, examples, recovery behavior and covered placement summary. Before touching server DATA, its [offline comparison](../Configuration/BuildingModels.md#compare-a-candidate-offline) can evaluate explicit local before/candidate files and canonical model paths. That script checks the additional filter only: it neither loads assets nor queries, writes or reloads a host.

The numbered steps below are dedicated-only actions. They establish the active scene policy and host log result; the offline table cannot replace them or prove actual asset resolution, ownership, quotas, burst capacity or successful placement.

1. Start a dedicated gameplay scene. Each scene owns its own `BuildingModelConfig`. A missing first file leaves the extra filter unrestricted. An invalid or unreadable first file pauses direct props, mounts, duplicator batches, covered entity clones, wheels, buttons, cameras, emitters, hoverballs, thrusters, balloons, lights and builder placement. A missing or uninitialized policy system also denies these requests.
2. After editing the file, run `rp_building_models_reload` on the dedicated host. The server command requires the host connection. An admin connection without host authority cannot reload. Check the host log for restrictions loaded, unrestricted, creation paused or previous policy retained.
3. A failed reload keeps the last successful snapshot. Deleting a previously loaded file does not clear its rules during that scene. Load `{}` successfully to reset. On a fresh scene, an absent file again means compatibility defaults. Keep the intended policy file installed across restarts.

Omitting `Allowed` leaves the set open. An empty `Allowed` denies every covered model. `Blocked` wins over approval. For example, the [two-wheel example](../Configuration/building-models.example.json) passes `models/construction/wheels/wheel_smooth_24.vmdl` and rejects `models/construction/wheels/wheel_race.vmdl`.

## Shared creation budget

The dedicated scene also loads [building burst limits](../Configuration/BuildingBurst.md) from `FileSystem.Data/darkrp/building-burst.json`. The default permits 50 roots in five seconds per authenticated account. A missing first file uses defaults. An invalid first file pauses all covered creation paths until repaired. Run `rp_building_burst_reload` from the dedicated host connection to reload only these limits. A failed reload keeps the last valid policy. After installing a file use `{}` to reset it.

A direct prop, mounted model (including a placeholder), wheel, button, camera, emitter, hoverball, thruster, loose balloon, loose light or builder block (catalog, tool or direct API) costs one root. A balloon or light with a separate rope anchor costs two. One successful world entity clone also costs one root, including a mounted prefab or component spawn. A paste costs the count of top-level entries in the validated clone, including disabled entries. Descendants still count under the independent object quotas. All covered paths share the same account capacity. Scene replacement resets the budget. Undo, deletion, reconnect and reload preserve committed charges until their original deadlines on the host real-time clock.

The host reserves burst capacity before quota admission and object creation, after loading and model preflight. Pending claims count during nested callbacks. The server rechecks the player, scene, policies, distinct roots, hierarchy, models and live quota before final tracking. A replaced policy, failed publication, changed account or unsuccessful settlement aborts the operation. Quota tracking rolls back on settlement failure. Cleanup restores outside attachments and requests destruction of partial roots before uncommitted reservations release. A later post-spawn event can repeat object tracking without charging again.

## Resolution and creation

| Request | Host decision point |
| --- | --- |
| Local or cloud prop | `PropSpawner.Spawn` delegates to `SpawnAt`. The placement tool also calls `SpawnAt` directly. Both reach the same check before allocation. |
| Mounted model | `MountSpawner.Spawn` checks before using bounds or allocating a prop. The tool can arrive while loading is incomplete. That attempt returns no objects. Retry after loading. |

Both paths require successful task completion and a current host player in the active scene. Direct props also require a ready model. With restrictions active, only a valid, non-error server model whose exact `Model.ResourcePath` passes the policy is accepted. Do not put the request identifier, package name, display name, mount title or client bounds in the allow list. No lowercasing, extension rewriting or alias substitution occurs at the check. Even a block-only list rejects a missing or noncanonical identity. A resolved compiled suffix such as `.vmdl_c` fails unless the engine has already returned a canonical `.vmdl` path.

With no restrictions, a completed mount load that has no local model can still use the existing placeholder. Preflight denial returns an empty list before object creation, ownership, network spawn, undo or post-spawn tracking. Loading, downloads, previews and earlier spawn events may already have occurred. The policy does not filter downloads or change client previews.

## Duplicator batches

The spawn menu, placement tool and duplicator tool converge on `DuplicatorSpawner.Spawn` and `PasteReady`. The dedicated server inspects the cloned `Dupe.Objects` that will be deserialized, after ID remapping and outside-reference cleanup. The quota estimate, preview models, icon renderer and package identifiers cannot establish approval.

1. Before `ReserveDupe`, a restricted policy walks all roots, children and component entries, including disabled ones. Every resolved `Prop` subtype needs an approved server model. A single denial rejects the batch without a quota claim or gameplay object.
2. A string or a reference containing only `Path` resolves through `Model.Load`. With both `Id` and `Path`, the server also deserializes the resource reference using the engine resolver. Both paths must resolve to the same approved resource path and the resolved GUID must match. Missing paths, unknown reference fields, invalid GUIDs, error models, unknown component types, malformed lists and ambiguous model keys fail closed. A relocated asset with a stale path may need a fresh copy.
3. The host stages the dedicated batch under its existing quota reservation. It checks the player, scene and policy before each network call. With restrictions active it scans the live objects and descendants for disallowed prop models each time. It checks again after the engine batch ends and after ownership callbacks before final quota tracking. A replaced policy snapshot cancels the operation, including a reload with equivalent rules that creates a new snapshot.
4. Failure after reservation uses the existing attachment restoration, partial-root destruction and quota release paths. Rejection produces no successful paste result for undo or post-spawn processing. If a network callback invalidates a previously approved batch, an earlier root may already have been sent. Rollback cannot guarantee that clients never saw it.

### Prefab scope and remaining gaps

With restrictions active, a game object containing a key with `Prefab` in its name is refused, including nested instances, source references, override patches and instance mappings. This conservative rule can reject harmless metadata. The preflight does not expand prefab patches. Fully serialized plain hierarchies are checked normally. Unrestricted policy keeps the existing prefab behavior.

The paste filter targets prop components. It does not cover arbitrary renderers or models assigned later by gameplay code. Independent world entity clones use the resolved hierarchy checks below. An empty allow list denies every covered prop but does not forbid a batch containing no prop models. The dedicated checks run after any loading and builder prewarm performed by the caller.

The live hierarchy scan repeats for each root under restrictions. Measure large batches and network callback timing on a populated dedicated server before making capacity claims.

## World entity clones and builder placement · PROP-63–83

**Dedicated entity placements share the rolling burst budget and retain independent object quotas.** The shared scene readiness check still requires successful initial model and burst configuration. Catalog, custom Builder tool and public API placements also share that budget and reserve one builder block. Individual tool clone paths are listed separately. Paths below are relative to `Code/`.

| Creation boundary | Existing admission and tracking |
| --- | --- |
| [`Spawner/EntitySpawner.cs`](../../Code/Spawner/EntitySpawner.cs) · `Spawn` and [`Spawner/MountPrefabSpawner.cs`](../../Code/Spawner/MountPrefabSpawner.cs) · `Spawn` converge on `EntitySpawner.SpawnPrefab` | The menu and placement tool raise spawn events. `LimitsSystem.ObjectsIn` estimates the available prefab hierarchy, including disabled descendants, or has no prefab estimate when unresolved. The dedicated helper reserves the resolved hierarchy independently, stages the clone disabled, configures, validates, publishes and reconciles quota. |
| [`Game/Entity/EntitySpawnerEntity.cs`](../../Code/Game/Entity/EntitySpawnerEntity.cs) · `DoSpawn` | Manual, signal and timed requests retain the component timer, MaxEntities and cancellable spawn event. A per-component guard suppresses nested requests. The dedicated helper checks the captured entity, prefab and current caller before success. Only then does the component add a weak reference, undo and post event. |
| [`Spawner/BuilderSpawner.cs`](../../Code/Spawner/BuilderSpawner.cs) · `Spawn` | The native event path checks permission and estimates one block. Dedicated placement reserves both limits before staging a disabled root through `BuildingModels.SpawnBuilder`. Other builds retain `BuilderProp.Create`. |
| [`Weapons/ToolGun/Modes/Builder/BuilderTool.cs`](../../Code/Weapons/ToolGun/Modes/Builder/BuilderTool.cs) · `Place` | Checks builder permission, one block, recipe, reach and tool admission. Returns on an invalid or destroyed `Create` result before tracking, undo, effects or the post-tool event. |
| [`Builder/BuilderProp.cs`](../../Code/Builder/BuilderProp.cs) · `Spawn` and `Create` | Both require a current owner on dedicated hosts. Both use the shared placement transaction. Only `Spawn` adds its own undo entry. |

[`GameLoop/GameManager.Spawn.cs`](../../Code/GameLoop/GameManager.Spawn.cs) and [`Weapons/ToolGun/Modes/SpawnerTool.cs`](../../Code/Weapons/ToolGun/Modes/SpawnerTool.cs) run pre-events before world placement. In [`GameLoop/LimitsSystem.cs`](../../Code/GameLoop/LimitsSystem.cs), pre-events check estimates against existing and pending objects. Post-events call `TrackNow` after publication. Only explicit reservations hold capacity through nested callbacks. A prop quota counts qualifying game objects, even when multiple Prop components share one object. Check **every** Prop model independently. BuilderProp has its own block limit. Preserve `BuilderPolicy`, tool checks, cancellation and the native limits.

### Independent construction tools · PROP-84–116

**All eight dedicated placement paths are integrated.** Wheel, Button, Camera, Emitter, Hoverball, Thruster, Balloon and Light require Building for new objects. Isolated checks cover admission and rollback. Dedicated multiplayer and clean-client verification remain open.

**Wheel placement · PROP-90–92**

Dedicated `WheelTool.SpawnWheel` binds the original RPC caller and player before the tool event. A matching wheel receives an authorized settings update unless placement is forced. The server checks the selected object and the same wheel again after the event. Authorized updates remain available with Building off or a full wheel quota. They create no undo entry or burst charge.

For new wheels, [`WheelTool.Placement.Server.cs`](../../Code/Roleplay/Modules/PropProtection/Server/Building/WheelTool.Placement.Server.cs) uses `ConstructionActor.PlaceSingle`. The six local wheel prefabs use ModelRenderer and ModelCollider without a Prop. The host checks every such model on the resolved source and staged hierarchy, including disabled children. A renderer is required. An invalid model, blocked path or unapproved model under an allowlist denies creation. The usual Prop checks still apply.

The wheel and its child joint anchor cost one burst unit. The live hierarchy must fit both the wheel and constraint limits. The host assigns ownership only to the new placement. It requires an unused wheel joint on the clone or creates a child anchor under the disabled root. The external target must stay accessible. A detached anchor, changed endpoint, stale session or failed publication cancels placement. Cleanup clears the staged joint link, restores outside attachments and removes the clone and its joint child, including a moved anchor. The selected object and its existing links remain independent.

Only success reaches tracking, undo, contraption stats and the placement post-event. Client previews, axis controls and local input effects are unchanged. A local effect does not confirm host acceptance. Other hosts retain native placement.

For QA, block `models/citizen_props/wheel01.vmdl` and try the basic wheel. Expect no clone. Clear the restriction and attempt nested placement at one remaining wheel slot. Refuse the first publication and retry. Expect one wheel and one undo entry after retry. Repeat with a connection replacement, denied endpoint, failed joint assignment and a moved anchor carrying a pre-existing child. Verify the prior parent and both owners survive. Live joint behavior, deferred destruction, rollback visibility and preview alignment still require dedicated verification.

**Button placement · PROP-93–95**

Dedicated `ButtonTool.Spawn` binds the authenticated player before the native action event. A new placement uses `ConstructionActor.PlaceSingle` and costs one burst unit. Welded and no-weld placements both add the constraint tag and must fit the live constraint quota. There is no separate button limit. A prefab without the tag can reach disabled configuration before the live quota check refuses it. It must never publish on refusal.

Both shipped prefabs place ButtonEntity on the root and a skinned renderer on a child. The host searches the root and descendants, including disabled children. It requires a button and a valid renderer in its hierarchy. The selected model must match the staged button. Every renderer and model collider in the source and live placement must pass the effective model policy. A referenced cap must stay inside the staged hierarchy.

Primary placement adds a fixed joint to the staged root. Secondary placement adds no joint. The original target must stay accessible. On refusal the transaction clears only its staged link, restores outside attachments, destroys the failed root and releases capacity. Only a successful new placement reaches tracking, undo, contraption stats and the placement post-event. Client previews and local input effects remain independent.

Primary input on a matching existing button edits it unless placement is forced. Secondary input does not edit. The host checks the selected object, button and renderer before and after the native pre-event. An authorized edit at full capacity consumes no new slots or undo. A model replacement requires Building enabled and an allowed model. With Building disabled, an authorized mode-only edit can retain the original model. A failed swap restores the previous model if the attempted value is still installed.

For QA, block `models/sbox/industrial/big_button/big_button.vmdl` and try Basic, then repeat with a blocked renderer on a disabled child. Expect no placement. Clear the restriction, set one constraint slot and refuse a welded publication after attaching a foreign child. Verify the original parent, ownership and undo count, then retry without a weld. At capacity, try an allowed edit and a denied model swap. Check both players' views, press behavior and actual joint removal on a live host.

**Camera placement · PROP-96–98**

Dedicated `CameraTool.Spawn` binds the current player and authenticated caller, validates the supplied view transform and preserves the native action veto. The host resolves only `entities/camera/camera_entity.prefab`. The request cannot select another prefab. Both the root model collider and child renderer use `entities/camera/model/camera_entity.vmdl` in the shipped prefab. The host checks all renderer and model collider paths, including disabled children, against the effective policy.

[`CameraTool.Placement.Server.cs`](../../Code/Roleplay/Modules/PropProtection/Server/Building/CameraTool.Placement.Server.cs) uses `ConstructionActor.PlaceSingle` for one burst unit and the independent camera and hierarchy quotas. The disabled clone must retain its root CameraEntity, local feed and non-main lens, rigidbody and model collider. The native alignment positions the lens at the captured view. Both static and movable placements start with motion off. Static cameras disable the body and use a static collider.

On refusal, lost ownership or missing components, restore outside attachments before restoring the surviving clone's original pose, head rotation, lens settings, camera field of view, static mode, collider and body state. Destroy the failed clone while reservations remain held. The host never changes the player's main view. Local view capture, input feedback and camera selection remain with the existing client. Only successful settlement reaches tracking, undo and the post-event.

For QA, block the camera model and expect refusal before cloning. Clear restrictions and set one camera slot. Try nested placement during publication, then refuse the outer request. Verify no undo entry, no residual camera or view switch and an immediate successful retry. Repeat with a connection replacement and a removed camera component. Compare lens alignment, static and movable body behavior, undo and remote visibility on a dedicated host.

**Emitter placement · PROP-99–101 / MAIN CFG-126**

Dedicated `EmitterTool.Spawn` requires a current caller and access to the selected object. Forced or unmatched placement uses `ConstructionActor.PlaceSingle` with Building enabled. The host matches the body to a registered `.smemit`, requires a single root EmitterEntity and checks all renderer and model collider paths, including disabled children. Both placements cost one burst root and count toward emitter and constraint limits. Only primary placement stages a fixed joint. Failure unlinks that joint, restores prior attachments and discards the clone. Tracking, undo and the post-event follow successful settlement.

The effect spawns separately when emission starts. The tool checks the registered `.semit` and its resolved prefab through settlement. It requires ParticleEffect and permits cone, box, sphere or ring emitters and sprite, light or trail renderers. Other components, nested prefab instances, prefab spawning, collision and follower prefabs are refused. Custom effects outside this subset cannot be placed with this tool. This check covers tool requests only. Later resource reloads, context-menu changes and runtime particle creation are separate paths.

An existing primary edit requires access to both the hit object and the matching emitter. It consumes no placement capacity. A null effect retains the current validated effect. Only Mode, ToggleInput, HoldInput and ManualOn are accepted in settings. A failed recheck restores prior values. Secondary input on a matching emitter does nothing unless forced.

For QA, block `entities/emitter/emitter_sprinkler.vmdl`, then test a particle prefab with a disabled model. Neither should clone. Allow the shipped sprinkler and sparks, give one emitter slot and try a nested placement during publication. Revoke endpoint access or refuse publication with an outside child attached. Expect the original parent and owner, no weld or undo, and immediate retry. Verify one undo on success, constraint limits even without welding, and effect edits at capacity. Check live particle playback, input, preview, weld physics and remote rollback visibility.

**Hoverball placement · PROP-102–104 / MAIN CFG-126**

Dedicated `HoverballTool.Spawn` always creates a new root. It requires Building enabled, the current player, a usable undo stack and permission on the exact target. Preview and existing-item controls are unchanged. The host matches the prefab to a registered `.hdef` and checks all renderers and model colliders, including disabled children. The current body uses `entities/hoverball/hoverball_morph.vmdl` and the legacy body uses `models/dev/sphere.vmdl`.

`ConstructionActor.PlaceSingle` charges one burst root and checks both hoverball and constraint limits. Permitted world hits remain unwelded. Other hits require the new fixed joint to retain its original endpoint. The staged root must retain the same HoverballEntity, rigidbody, local effect child if present, renderers, model colliders and models through commit. Custom bodies with preinstalled joints are refused. Failure unlinks the staged weld and restores outside attachments before destruction. Tracking, undo and the post-event follow settlement.

For QA, disable Building and try both bodies. Expect no clone. Re-enable it, set one hoverball slot and attempt nested placement during publication. Revoke access or lower the limit to zero before commit and verify no undo, no surviving joint and intact outside attachments. Restore the limit and retry immediately. Expect one hoverball and one undo. Check preview, controls, hover physics, world placement where authorized and remote cleanup live.

**Thruster placement · PROP-105–107 / MAIN CFG-126**

Dedicated `ThrusterTool.Spawn` resolves the hit object and matching parent on the host. A primary edit requires access to both, the original component, current actor and native action approval. It uses no creation capacity and remains available with Building off. The tool accepts power from 0 through 4, invert, hide effects, activate and reverse bindings and an optional sound. It decodes settings before mutation. Secondary input on a match leaves settings unchanged.

Forced or unmatched placement requires Building enabled. The host matches a registered `.tdef` and checks the root ThrusterEntity, rigidbody, optional local effect, renderers and model colliders including disabled descendants. Preinstalled joints are refused. Primary placement welds only to a permitted target without the world tag. Secondary placement skips the weld. Both use `ConstructionActor.PlaceSingle`, cost one burst root and count toward thruster and constraint limits. On failure the host unlinks the staged weld, restores outside attachments and discards the clone. Only settlement earns tracking, undo and a post-event.

**Model list compatibility.** Of 31 shipped definitions, 29 reference `entities/thruster/fx_thruster.prefab`, including the default body. When the engine retains a nested prefab instance, active model restrictions refuse that body even if the visible model is allowed. The shared hierarchy rule remains in effect. The propeller and fire extinguisher bodies lack that nested reference. A propeller with a null effect is supported.

For QA, disable Building and verify primary edits still work while forced placement fails. Re-enable with one slot, try nested creation and revoke access during publication. Expect no retained weld, undo or charge. Retry immediately and check one undo. Test both input modes, the default body with and without restrictions, and the propeller. Verify preview, axis selection, input bindings, sound, native weld and remote cleanup live.

**Balloon placement · PROP-111–113**

Dedicated `BalloonTool.Spawn` matches a registered `.bdef` and checks prop, renderer and collider models, including disabled children. Length must be 0–500, force −10 to 10 and tint finite. The host stages lift and tint before publication. Loose placement costs one burst unit. Flexible and rigid ropes each cost two, including the external anchor. Both use the balloon quota and the independent prop limit. A rigid balloon starts above the selected point by the requested length and uses a fixed-length spring without a Verlet rope.

A primary edit requires the current player, native approval and access to the hit object, balloon and any rope endpoint. It can change lift, tint, length and rigidity at capacity or with Building off. A secondary hit on an existing balloon leaves it unchanged unless forced. Forced creation always uses the placement gate.

For QA, block `models/sbox/playground/balloon/balloon.vmdl`, then allow it, reserve two burst units and set one balloon slot. Refuse the body after its anchor publishes. Verify the original target and any outside child survive. Retry immediately and expect one undo. Check rigid and flexible teardown, loose placement, actual lift, tint and remote visibility live.

**Light placement · PROP-114–116**

Dedicated `LightTool.PlaceOrUpdate` loads `entities/sents/lights/bulblight.prefab` on the host. Both the lit and unlit renderers use `models/sbox/industrial/light_bulb_fitting/light_bulb_fitting.vmdl`. The host checks both, including the hidden view, and requires the original local views, lamp and moving rigidbody. A loose bulb costs one burst unit. A rope-mounted bulb costs two. Both consume the light quota.

The host decodes the whole settings update before applying it. Unknown fields, invalid animation or shadow values and out-of-range lighting controls reject the update. Rope length clamps to 0–512 with a fallback of 64 for non-finite input. Only the spring and rope referenced by the bulb's own `LightToolRope` can change length. An authorized primary edit needs no free placement capacity. A secondary hit on an existing bulb does nothing unless forced.

For QA, block the fitting model and verify refusal even when the offending renderer is hidden. Allow it and set a single light slot. Refuse the second publication and retry on the same target. Expect one bulb and one undo. Revoke access to the rope endpoint before editing and check that the length stays unchanged. Verify illumination, toggles, shadows, loose physics, undo and remote cleanup live.

**Host integration order**

1. On a dedicated host, bind the authenticated RPC caller and the tool's original player with `BuildingModels.ConstructionActor.TryBind(player, Rpc.Caller, out var actor)` before callbacks. Keep owner-only dispatch, input checks, target permissions, tool vetoes and native quota checks. Reject a player or tool change after a callback. The actor verifies the current account, session, active scene and exact player lookup. It grants no access by itself.
2. The host resolves an existing match before deciding whether to create. For an edit, require access to the hit object, matching entity and related endpoints. Recheck the original actor and access after the native pre-event and before mutation. A forced request or missing match goes through creation admission.
3. For one independent placement, call `actor.PlaceSingle` after native admission. It calls `actor.TryAuthorizeCreation(out var current)` internally. It checks Building, scene policy readiness and a limits system. Recheck `current()` and the same target rights after loading, before publication, after callbacks and through commit. A successful policy replacement invalidates the pending check. Rejection stops the attempt. This check neither resolves models nor reserves slots.
4. Resolve the exact host-approved prefab and inspect disabled descendants. For one independent root, use the existing prefab transaction once with caller revalidation and disabled configuration. Validate required components, selected resources and transforms separately. Retain native tag and ownership semantics. Reconcile all live categories, including extra components and disabled children, before publication and settlement. A tool pre-event estimates its category. It reserves nothing. Native post tracking may repeat after commit without another charge.
5. Apply the Building switch to **new construction**. A pure update still requires a live actor, loaded settings, authorized existing target and native action approval. It consumes no new root or quota. Keep removal, undo, grant revocation and cleanup outside the creation gate.

**Single-root contract · PROP-87–89**

```csharp
// After binding the actor, loading, native admission and the new-placement decision.
var root = actor.PlaceSingle( prefab, transform, ConfigureDisabled, StillAllowed );
if ( !root.IsValid() || root.IsDestroyed ) return;
// Only now report the root, record undo and emit success feedback.
```

- Pass the exact host-approved prefab and a validated transform. `ConfigureDisabled(GameObject root)` runs once on the staged clone. Validate required components and resources, apply settings and tags, and return false on refusal. Limit changes to the clone and its new children. Do not publish, set ownership, reserve capacity, await work, mutate the target or create another independent root inside it.
- `StillAllowed()` is a mandatory repeatable check on the original tool, target and all related endpoints. Capture the authenticated identities before native callbacks. Do not run pre-events or send feedback in this predicate. The helper separately checks the bound session and active player, Building, the current model and burst snapshots and the original limits system. Replacing a snapshot during placement invalidates the request.
- The helper inspects the resolved source under the effective model policy, holds one burst slot and reserves its hierarchy against independent limits. It checks the disabled clone before configuration, reconciles the configured hierarchy before publication, and checks ownership, actor and models through network callbacks and commit. Disabled descendants and generated constraint tags count toward applicable limits. Successful settlement charges one burst unit per separately published root. Do not add another charge in a post-event.
- Ordinary refusal returns null. Exceptions unwind after cleanup. While claims are held, restore pre-existing attachments to surviving prior parents, separate independently tracked nested roots and destroy the surviving staged clone. Only this attempt's pending capacity is released. External side effects, detached objects and already queued destruction still require live verification.

**QA reproduction.** Set one prop slot and two burst units over ten seconds. During publication, try a nested placement, then refuse the outer one. Expect no new root and an immediate retry. Delete the successful retry. With spare prop quota, try a direct prop during the next placement. It must lose the last burst slot to the pending request. Replace the model policy during publication and expect rollback and a free retry. Repeat with a malformed burst reload and expect the original claim to survive. Attach an existing child with a known parent during a refusal and verify restoration. With two free units, commit an independent nested root, then fail the outer placement. Expect one surviving root and one remaining unit.

**Rope transaction · PROP-108–110 / MAIN CFG-126**

The server-only `ConstructionActor.PlaceRope(prefab, transform, target, localAnchor, configure, canPlace)` helper handles both balloon and light ropes. Keep existing edits outside creation admission. Use `PlaceSingle` for a new body without an anchor.

A rope needs two available burst units and one combined quota reservation before cloning. The initial estimate covers the prefab hierarchy and an empty anchor. The host checks both live hierarchies together before either publication and again at commit. The anchor is a separate publication parented to the exact pre-existing target. The target and its other children retain their owners and consume no new quota. The ordinary single-root and paste paths retain their own hierarchy rules.

The caller must resolve the host prefab, validate tool settings and all visible and disabled models, retain the native veto and supply a repeatable `canPlace` check. The helper creates the disabled body and anchor. In `configure(body, anchor)`, set up the spring, cleanup with DestroyOnDetach false, two-point line and optional Verlet rope. Only a rigid balloon can omit the Verlet rope. Finish body configuration before returning. Leave ownership, publication and settlement to the helper. Only a returned body permits tracking, undo, statistics or a post-event.

The host publishes anchor first and body second. One commit charges both. Network visibility is sequential, so check for transient remote anchors in live QA. Rejection detaches the failed anchor from the target, restores outside attachments, disarms cleanup and joint links and destroys both staged objects while claims are held. With one burst slot expect no clone. With two, refuse the second publication and immediately retry on the same target. Check the original parent and owner, one successful pair, two committed units and one undo.

On rejection, retain claims until outside attachments are restored and all attempted joints, anchors and surviving staged roots are cleaned up. Suppress tracking, undo, contraption feedback and success events. Test each caller with Building off and on, a denied child model, revoked access during the pre-event and nested placement at the last slot. Refuse the second rope publication and verify neither object remains and both reservations are reusable. Verify an authorized edit at full capacity and removal with Building off.

### Catalog builder placement

Dedicated `BuilderSpawner.Spawn` checks readiness before handing the request to the server. `TryPrepareBuilder` requires an active connected player, the enabled Building module and ready scene settings. Any active model restriction denies catalog placement before a gameplay root is allocated. This includes a block list containing only an unrelated model and an empty allow list. A recipe creates runtime geometry with no stable file path to compare. A material identifier or preview cannot establish approval. Catalog lookup, geometry generation for previews and material loading can already have occurred.

With unrestricted models, the server verifies the catalog piece, generated model cache entry, material, permission and available block count. It calls `BuilderProp.ConfigureBlock` on a disabled root. Dedicated public API calls use the same staging and settlement routine with a separate recipe validator. Before and after network spawn, it verifies the policy snapshot, caller, block identity, leased recipe key, renderer and collider models, ownership and available quota. A failed network call or changed validation returns no placement. A failed reload retains the last valid policy. A replacement snapshot invalidates pending work. Load `{}` with `rp_building_models_reload` to clear model restrictions.

**Quota and rollback.** Before creation, the server reserves one burst root and one builder block. Other attempts see both pending claims. `CanPublishRoot` replaces this attempt's estimate with the configured hierarchy. Commit checks the original connection, account and player ownership again, tracks the block and settles the burst charge once. The native post-spawn event can safely track the same root again. A failed settlement reverses tentative tracking.

A failed attempt keeps its claims through cleanup. For a surviving staged root, restore pre-existing attachments to their captured parent or the scene if that parent is gone. Catalog blocks create no children, so detach remaining children to the scene before destroying the block. A separately committed nested request keeps its own quota and charge. Destruction already queued by another callback can prevent restoration. Network changes may be briefly visible and unrelated callback effects can persist. Verify model lease release and the cost of capturing scene parents on a populated host.

The catalog preview and public recipe calls still require shared signatures. The server-only placement implementation lives in [`Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Builder.Server.cs`](../../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Builder.Server.cs). Duplicator checks remain independent.

### Direct procedural blocks · PROP-78–83

**Source compatibility.** The signatures, defaults, saved recipes and client preview remain unchanged. Dedicated callers must supply the current connected player's owner and check the result before using it. Both APIs return null on ordinary refusal, including ownerless placement, a stale session, unavailable limits, active model restrictions, invalid geometry, exhausted capacity or failed network publication. Other hosts retain their previous behavior. No new switch, RPC or command is required.

```csharp
var block = BuilderProp.Spawn( recipe, transform, owner );
if ( !block.IsValid() || block.IsDestroyed ) return;
// Spawn has already tracked the block and recorded undo.
```

- Use `Spawn` for a recipe and automatic undo. It resolves the recipe and loads local materials. Pending workshop materials retain the existing delayed loading behavior. The dedicated path skips the old public Create and TrackNow sequence.
- Use `Create` for a validated shape key and caller-managed undo. Pass null for a custom piece ID. A catalog ID must match its exact key. Check the same result guard before undo, effects or post events. The custom Builder tool keeps its interval, reach, path and action checks. Its pre-event runs before reservation. A nested success there can leave no capacity for the outer request.
- Supply the actual authenticated actor from host context. Neither method establishes who initiated an external addon's request. There is no dedicated ownerless fallback. Callers must not publish, reserve or charge the returned root again.

**Settlement and rollback order**

1. [`BuildingModels.BuilderApi.Server.cs`](../../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.BuilderApi.Server.cs) resolves the active player. `TryPrepareProcedural` requires the enabled Building module, an unrestricted policy, builder permission and a limits system. Custom keys must survive native formatting and parsing. Position must be finite, scale positive and finite, and rotation usable.
2. `PlaceBuilder` holds one shared burst root and one builder block before allocation. It retains the disabled root while `ConfigureBlock` builds geometry. Before publication it verifies the live recipe, exact block, leased key, cache, renderer, collider, owner and session and reconciles quota via `CanPublishRoot`. Children and duplicate builder components invalidate the attempt.
3. Require successful publication. Recheck after callbacks and during commit, including owner registration. Return the root only after tracking and burst settlement. Only then add undo.
4. On refusal or exception before commit, restore prior attachments, detach remaining children and destroy the surviving staged root while claims are held. Release quota then burst. Independently committed placements remain. Exceptions can propagate after cleanup. External callback effects and transient visibility remain possible.

For QA, start with a unit box, unrestricted policy and live owner. Reject a mismatched catalog ID, out-of-range dimension, unused parameter, zero scale, nonfinite position or invalid rotation. Stage a valid block and swap its collider, change its recipe, replace the player or revoke permission. Expect validation failure. Reload an unrelated blocked model, then clear the file with `{}` and reload. The old validator must stay invalid. A fresh request may proceed. Check native pipe and bend recipes and delayed material callbacks separately.

### Dedicated clone sequence and limits

The two dedicated boundaries call `BuildingModels.SpawnPrefab`. The host resolves the exact file, checks the source, reserves one burst slot and then reserves its object categories before cloning. Disabled descendants count. Loading must finish on the caller side. A completed preview setup signals readiness only. Preview models and client metadata never establish model approval. Restricted content must survive checks immediately after cloning, after native configuration and ownership, before network publication, after the network callback and during quota commit. Replacing either the model or burst snapshot invalidates the attempt. A rejected reload preserves the effective rules.

The quota reservation replaces its estimate with the live hierarchy before publication. It rejects attached pre-existing objects, tracked objects, world or player members, paid or foreign ownership and quota overflow. The final commit reconciles again after callbacks. Commit tracks the actual objects and settles the single burst claim for the original account. Failed settlement removes those quota entries. Repeated post-event tracking deduplicates the same objects without charging again. Failure restores known outside attachments where the root remains available, destroys the failed clone and releases the pending reservation. No success result reaches undo or post-spawn code.

### Timer and signal ownership

Dedicated timers and host signals derive the owner from the host spawn ledger and the registered Ownable on the component or its parent. The connected account must still match both records and have a live player in the active scene. Neither network control nor an ambient RPC caller selects the account for automation. Ownerless map automation is denied. A reconnect can resume requests after the ownership binding is restored. Manual controls use the authenticated RPC caller. The component rechecks its player and caller through publication.

The component's interval, concurrent count and reentry guard remain independent. Its timer resets before the spawn event, including cancelled attempts. One nested request on another path needs its own capacity. If it succeeds and the outer request fails, only the outer reservation is released.

### Remaining risks

- A network callback can change a model or hierarchy after clients receive it. Destruction cannot retract a transient view or unrelated callback effects. A clone exception before a root is returned, detached children and objects created independently by handlers require live inspection. Verify mixed-owner attachment restoration with a second account.
- Source estimates cannot predict all generated components. Measure parent snapshots and repeated hierarchy scans on large scenes. Test simultaneous requests at the last available slot, nested creation and post-event deduplication. Changes after commit remain outside this check.

Isolated evidence included the real caller sources compiled in server and client variants with game doubles. The Protection harness exercised the server helper with simulated prefabs and callbacks. It did not execute a dedicated scene, real asset loading or replication.

### Integration plan for remaining paths

1. After host authorization, loading and prewarm, recheck the original connected actor and active player. Capture the exact server prefab file used for cloning. Call `BuildingModels.TryPreparePrefab(player, prefab, out validate)` or `BuildingModels.TryPrepareBuilder(player, out validate)` from server code. Both require a ready dedicated scene and enabled Building. False stops creation. These internal checks allocate no game objects for placement and reserve no capacity. Resolving the prefab can populate the engine cache.
2. The prefab check resolves the file's own scene. Missing source data, invalid files, failed resolution or wrong source deny preflight. With restrictions, inspect disabled descendants and every Prop against the exact resolved model path. Missing components, nested prefab instances with unverifiable overrides and procedural BuilderProp are denied conservatively. Builder geometry is generated from recipes and has no portable model path. Even block-only restrictions therefore pause dedicated catalog placement. With unrestricted models, require a real BuilderProp on the live builder root. This decision does not change existing paste handling or impose an allow list on arbitrary renderers.
3. For additional player-owned paths use the procedural check above. Complete all awaits, then hold `BuildingModels.Reserve(player, 1)` and `limits.ReserveBuilder(actor)` through cleanup. Attach the burst claim to the quota batch and reconcile the configured root with `CanPublishRoot`. Reject ownerless dedicated creation.
4. Create disabled and retain the root immediately. Reuse the disabled-root configuration step before network publication. Run `validate(roots)` after configuration, before publication and after callbacks. Require successful publication. Pass the validator into final quota commit for the ownership recheck. The validator binds the original player, connection, scene system and model snapshot. The separate burst claim checks its own snapshot. Return success and publish undo, tracking events or component counters only after settlement. On failure restore outside attachments and destroy only this attempt's objects before releasing claims.
5. Preserve preview and spawn signatures for both builds. Keep policy and settlement in server files with guarded shared dispatch. No new player command or reload is needed. Existing model and burst reloads are independent.

### QA for integrated and pending callers

- Try both entity entry points, the mounted variant and the separate component. Use a permitted root with a disabled blocked descendant, then put two Prop components on one object with the second blocked. Expect rejection before cloning. Repeat with missing component data, a nested instance, unresolved file and an error model.
- With unrestricted settings, place a catalog piece and confirm a single owned root and one tracked block after the event. Repeat at full block quota, with a stale cached model, and with an unrelated block-only policy. Expect no new root. Reset with `{}`, then separately disable and re-enable Building. Force a collider change before publication, disconnect during publication and retry. Verify no successful undo entry on failure. Exercise menu and placement-tool catalog requests separately from the custom Builder tool.
- Set one block and two burst roots over ten seconds. Reenter catalog placement during network publication and refuse the outer request. Expect both to fail and an immediate retry to succeed. Replay the native post event, then delete the accepted block. Only one burst slot should remain. During the next publication, attempt a direct prop and a block. Both must fail while the outer placement succeeds. Deleting it and reconnecting must preserve both charges until expiry.
- With two slots in both limits, commit a nested block and refuse the outer request. Expect the inner block to survive with exactly one slot available for retry. Repeat with a malformed burst reload during publication (pending claim survives), then a valid replacement (pending placement fails and releases capacity). Swap the connection for another with the same account or change ownership during publication. Expect refusal. Attach an existing child to a staged block and refuse or throw. Verify the child returns to its original parent.
- Mutate a model after cloning, replace the policy during a callback, reconnect the same account, change scene, attach an existing foreign object or fail publication. Expect no surviving creation, leaked quota, undo entry or charged failed attempt. Preserve the foreign object. Verify transient visibility with an observer. Check disabled descendants and missing components using real packaged prefabs on a dedicated host.

## Verification and QA

The isolated engine build included [`Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Server.cs`](../../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Server.cs) explicitly. The current Protection project includes this scene policy and the burst settings sources. Both direct spawners compiled against engine references with and without SERVER using isolated game dependencies. Temporary simulations of the real loader and scene policy plus extracted spawn methods passed 27 checks. Existing protection and caller checks cover regressions. These checks do not exercise engine asset resolution.

On a dedicated host, try both wheels through the menu and placement tool, a cloud alias resolving to the blocked wheel, and a mount missing on the host. Under restrictions expect zero denied objects, undo entries and quota changes. Repeat with full quota and the approved wheel. Verify a remote admin cannot reload, a bad first load pauses, a malformed edit retains the active block and a successful reset permits normal fallback. Record actual server resource paths for local, cloud and mounted models. Repeat with a blocked second root, a disabled blocked child, two prop components on one object, conflicting GUID and path, repeated Path, and a prefab override. Expect zero network calls on preflight failure. Change a model in deserialize, network and batch-end callbacks. Check both clients for transient objects, verify attached map objects survive and retry a valid paste at the quota limit.

For PROP-48–50, isolated server and client compilations included the actual duplicator and shared paste source with engine references and game doubles. The original PROP-48 fixture supplied a different spawner and omitted the nested policy directory. It passed 174 existing checks plus three static caller checks. A temporary variant included the production spawner's model hook, real loader and scene policy with engine doubles. It passed 28 additional checks covering preflight, staging, callback rejection, disconnect, policy replacement, attachment restoration and quota retry. QA should add permanent coverage for this hook and verify GUID resolution against installed assets.

### Burst verification

For entity placement, set two roots in ten seconds with object quota high enough for a multi-prop prefab. Place a direct prop, then use the last slot for the prefab. Attempt a nested paste during publication. Expect denial and a single charge for the full prefab. Repeat with a mounted prefab and a timed component. Force a failed publication, clock regression or valid burst replacement during the attempt and expect the slot and quota to be available for retry. A malformed edit keeps the previous snapshot. After success, deletion, reconnect and shortening the window must preserve the old deadline. Repeat with a one-prop quota and expect the multi-prop prefab to fail without a charge.

On the dedicated host, compare an ownerless map component, a disconnected owner, a player lost during publication and a registered owner with a live player. Only the last should create an entity. Transfer network control to a second account and verify the original owner's capacity is used. Check manual, timer and signal attempts against the same final slot. Isolated component simulations used a stand-in clock, player lookup and event transport. Actual timer scheduling, mounted assets and replication still require a live run.

Use two roots over ten seconds and enough independent prop quota. Create one direct prop, reject a two-root paste without creating anything and accept a mounted model. Delete both and reconnect. A new attempt must fail before the original deadline and succeed at expiry. Check a second account independently. Repeat with a two-root paste first and attempt a nested direct spawn from a network callback. The nested attempt must fail. A failed reload should leave the pending batch valid. Replacing the snapshot or disconnecting during the batch must roll back both roots and allow a fresh retry with the full budget.

Repeat under full prop quota, with a failed network spawn, and with ownership callbacks that change the hierarchy. Verify actual client visibility during rollback and attachment restoration. Measure the cost of capturing existing scene parents for direct spawns as well as pastes. Isolated scene simulations and engine-reference builds cover the reservation logic. They do not establish live callback order, asset resolution, visibility or frame costs.
