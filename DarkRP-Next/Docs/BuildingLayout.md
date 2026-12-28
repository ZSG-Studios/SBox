# Civilian building source layout

This index points contributors to the current civilian building and prop-protection sources. Paths and links are repository-relative unless a section says otherwise.

Start with the project rules in [AGENTS.md](../AGENTS.md), the module boundaries and public API in [Architecture.md](Architecture.md#rp-entry-points), and the feature scope in [Plan.md](Plan.md). The detailed behavior references are [building placement and model checks](Property/BuildingModels.md), [operator model policy](Configuration/BuildingModels.md), and [module switch behavior](Configuration/ModuleChecks.md).

There is no separate `CONTRIBUTING.md` in this repository. `AGENTS.md` is the active contribution and ownership guide.

## Module layout

The roleplay-owned implementation lives under [`Code/Roleplay/Modules/PropProtection`](../Code/Roleplay/Modules/PropProtection).

| Folder | Side | Contents |
| --- | --- | --- |
| [`Shared`](../Code/Roleplay/Modules/PropProtection/Shared) | Server and client assemblies | Public action names, host API signatures, sharing data, and the shared duplicator partial. Host behavior stays behind `#if SERVER`. |
| [`Server`](../Code/Roleplay/Modules/PropProtection/Server) | Dedicated host | Ownership, grants, disconnect cleanup, quota reservations, paste execution, and private feedback. |
| [`Server/Building`](../Code/Roleplay/Modules/PropProtection/Server/Building) | Dedicated host | Building policy, creation transactions, procedural blocks, ropes, undo admission, and the eight civilian tool placement guards. |

The module currently has no `Client` folder. Client previews and ordinary tool presentation remain with their native tool sources. Add a module-local `Client` folder only when presentation is owned by PropProtection and does not belong with an existing tool.

Use `.Server.cs` for host-only implementation. Use an unqualified `.cs` file in `Shared` only when both sides need the declaration or the engine requires a shared signature. Partial filenames begin with their owning type, followed by the responsibility and side. Examples include `BuildingModels.Construction.Server.cs` and `DuplicatorSpawner.Paste.Server.cs`.

## Public contracts

- [`Props.cs`](../Code/Roleplay/Modules/PropProtection/Shared/Props.cs) owns the `DarkRPNext.Api.Rp.Props` entry points. Client calls fail closed.
- [`PropAction.cs`](../Code/Roleplay/Modules/PropProtection/Shared/PropAction.cs) defines the action vocabulary used by callers.
- [`PropSharing.cs`](../Code/Roleplay/Modules/PropProtection/Shared/PropSharing.cs) contains shared sharing data.
- [`DuplicatorSpawner.Paste.cs`](../Code/Roleplay/Modules/PropProtection/Shared/DuplicatorSpawner.Paste.cs) keeps the cross-side duplicator signature. Execution lives in the matching server partial.

## Command entry points

- [`GameManager.Builders.cs`](../Code/Roleplay/Core/Shared/GameManager.Builders.cs) declares the cross-side `rp_builder` and `rp_builder_confirm` commands. It forwards requests without deciding authority.
- [`GameManager.Builders.Server.cs`](../Code/Roleplay/Core/Server/GameManager.Builders.Server.cs) validates the current player and settings, manages confirmation state, and calls the `Rp.Props` trusted-builder API on the host.
- [`BuildingModels.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Server.cs) declares and handles the host-admin `rp_building_models_reload` and `rp_building_burst_reload` commands. The policy and budget implementations remain under `Code/Roleplay/Configuration` as listed below.
- [`Player.ConsoleCommands.cs`](../Code/Player/Player.ConsoleCommands.cs) declares native `undo`. PropProtection does not replace that command. It contributes the rope admission listener linked in the transaction table below.

The [Architecture API table](Architecture.md#rp-entry-points) is the contract index for compiled `Rp.Props` callers. Commands are adapters around those contracts or around host policy services. Do not move player command declarations into `Props.cs` or treat a preview callback as authorization.

## Host ownership and quotas

- [`PropProtection.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/PropProtection.Server.cs) owns the scene ledger, ownership attribution, direct permission decisions, and lifecycle entry points.
- [`PropPolicy.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/PropPolicy.Server.cs) and [`PropShares.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/PropShares.Server.cs) hold per-prop policy and expiring grants.
- [`PropProtection.Disconnect.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/PropProtection.Disconnect.Server.cs) handles freeze, restoration, and grace cleanup.
- [`TrustedBuilders.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/TrustedBuilders.Server.cs) owns scene-local trusted-builder grants.
- [`LimitsSystem.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/LimitsSystem.Server.cs) adds transactional quota reservations to the native [`LimitsSystem`](../Code/GameLoop/LimitsSystem.cs).
- [`DuplicatorSpawner.Paste.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/DuplicatorSpawner.Paste.Server.cs) executes protected paste work. [`PropCopy.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/PropCopy.Server.cs) handles protected copy decisions.
- [`ShareFeedback.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/ShareFeedback.Server.cs) validates inspector requests and sends private results.

## Host building transactions

[`BuildingModels.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Server.cs) owns the scene policy and reload commands. The remaining `BuildingModels` partials split work by boundary.

| Source | Responsibility |
| --- | --- |
| [`BuildingModels.Hierarchy.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Hierarchy.Server.cs) | Resolved prefab hierarchy inspection and single-root placement. |
| [`BuildingModels.Construction.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Construction.Server.cs) | Authenticated construction actor and single-root authorization. |
| [`BuildingModels.Procedural.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Procedural.Server.cs) | Procedural shape validation. |
| [`BuildingModels.Builder.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Builder.Server.cs) | Catalog and builder placement transaction. |
| [`BuildingModels.BuilderApi.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.BuilderApi.Server.cs) | Dedicated `BuilderProp` API integration. |
| [`BuildingModels.Rope.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Rope.Server.cs) | Atomic body and anchor placement. |
| [`BuildingModels.RopeBody.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.RopeBody.Server.cs) | Rope body model and component validation. |
| [`PropProtection.RopeUndo.Server.cs`](../Code/Roleplay/Modules/PropProtection/Server/Building/PropProtection.RopeUndo.Server.cs) | Mixed-owner rope undo admission. |

The eight dedicated civilian placement guards are [`Wheel`](../Code/Roleplay/Modules/PropProtection/Server/Building/WheelTool.Placement.Server.cs), [`Button`](../Code/Roleplay/Modules/PropProtection/Server/Building/ButtonTool.Placement.Server.cs), [`Camera`](../Code/Roleplay/Modules/PropProtection/Server/Building/CameraTool.Placement.Server.cs), [`Emitter`](../Code/Roleplay/Modules/PropProtection/Server/Building/EmitterTool.Placement.Server.cs), [`Hoverball`](../Code/Roleplay/Modules/PropProtection/Server/Building/HoverballTool.Placement.Server.cs), [`Thruster`](../Code/Roleplay/Modules/PropProtection/Server/Building/ThrusterTool.Placement.Server.cs), [`Balloon`](../Code/Roleplay/Modules/PropProtection/Server/Building/BalloonTool.Placement.Server.cs), and [`Light`](../Code/Roleplay/Modules/PropProtection/Server/Building/LightTool.Placement.Server.cs).

## Native civilian building sources

These sources are outside the roleplay module because they own general sandbox construction, spawning, or presentation.

- [`Code/Builder`](../Code/Builder) owns recipes, generated geometry, materials, `BuilderProp`, build queues, and native builder admission.
- [`Code/Spawner`](../Code/Spawner) owns the common spawner interfaces and prop, mount, entity, builder, and duplicator entry points.
- [`BuilderTool`](../Code/Weapons/ToolGun/Modes/Builder/BuilderTool.cs) and its neighboring files own tool input, preview flow, snapping, alignment, and menus.
- [`GameManager.Spawn.cs`](../Code/GameLoop/GameManager.Spawn.cs) owns native spawn event adaptation.
- [`LimitsSystem.cs`](../Code/GameLoop/LimitsSystem.cs) owns native category counts and post-spawn tracking. The server partial above adds reservations.
- [`Ownable.cs`](../Code/Components/Ownable.cs) is the native ownership component and access adapter.
- [`UndoSystem.cs`](../Code/Player/UndoSystem/UndoSystem.cs) owns undo history and dispatch. PropProtection contributes only its server-side admission listener.

## Preview, scene, and configuration owners

Preview code remains with the native tools. [`BuilderTool.OnControl`](../Code/Weapons/ToolGun/Modes/Builder/BuilderTool.cs) advances the selected [`BuilderFlow`](../Code/Weapons/ToolGun/Modes/Builder/BuilderFlow.cs) and calls its local `DrawPreview` path. [`BuilderGeometry`](../Code/Builder/BuilderGeometry.cs) and [`BuilderModelCache`](../Code/Builder/BuilderModelCache.cs) create and cache preview models. [`BuilderShapeMenu`](../Code/Weapons/ToolGun/Modes/Builder/BuilderShapeMenu.cs) owns shape selection, while [`BuilderPlacement`](../Code/Weapons/ToolGun/Modes/Builder/BuilderPlacement.cs), [`BuilderAlignment`](../Code/Weapons/ToolGun/Modes/Builder/BuilderAlignment.cs), and [`BuilderSnapMarkers`](../Code/Weapons/ToolGun/Modes/Builder/BuilderSnapMarkers.cs) own placement and overlays.

The ordinary tool sources own their previews and settings UI. [`WheelTool`](../Code/Weapons/ToolGun/Modes/Wheel/WheelTool.cs), [`ButtonTool`](../Code/Weapons/ToolGun/Modes/Button/ButtonTool.cs), [`EmitterTool`](../Code/Weapons/ToolGun/Modes/Emitter/EmitterTool.cs), [`ThrusterTool`](../Code/Weapons/ToolGun/Modes/Thruster/ThrusterTool.cs), [`BalloonTool`](../Code/Weapons/ToolGun/Modes/Balloon/BalloonTool.cs), and [`LightTool`](../Code/Weapons/ToolGun/Modes/Light/LightTool.cs) implement `DrawPlacementPreview`. [`HoverballTool.OnControl`](../Code/Weapons/ToolGun/Modes/Hoverball/HoverballTool.cs) draws its preview directly. [`CameraTool`](../Code/Weapons/ToolGun/Modes/Camera/CameraTool.cs) places from the active view and does not draw a world placement preview. These client visuals do not establish host approval.

The relevant scene systems are [`PropProtection`](../Code/Roleplay/Modules/PropProtection/Server/PropProtection.Server.cs) for ownership and cleanup, [`BuildingModels`](../Code/Roleplay/Modules/PropProtection/Server/Building/BuildingModels.Server.cs) for dedicated building policy, [`LimitsSystem`](../Code/GameLoop/LimitsSystem.cs) for quotas, [`BuilderPolicy`](../Code/Builder/BuilderPolicy.cs) for native builder admission, and [`BuilderBuildQueue`](../Code/Builder/BuilderBuildQueue.cs) for generated-model work. `BuilderProp`, the placed tool entities, `Ownable`, rope helpers, and joints are components attached to game objects rather than scene systems.

Configuration is host-owned under [`Code/Roleplay/Configuration`](../Code/Roleplay/Configuration). [`RpConfig.Server.cs`](../Code/Roleplay/Configuration/RpConfig.Server.cs) and [`RpSettings.Server.cs`](../Code/Roleplay/Configuration/RpSettings.Server.cs) own module switches and shared limits. [`BuildingModelPolicy.Server.cs`](../Code/Roleplay/Configuration/BuildingModelPolicy.Server.cs) owns `darkrp/building-models.json`. [`BuildingBurstPolicy.Server.cs`](../Code/Roleplay/Configuration/BuildingBurstPolicy.Server.cs) and [`BuildingBurstBudget.Server.cs`](../Code/Roleplay/Configuration/BuildingBurstBudget.Server.cs) own `darkrp/building-burst.json` and its per-account claims. Operator behavior is documented in [BuildingModels.md](Configuration/BuildingModels.md) and [BuildingBurst.md](Configuration/BuildingBurst.md).

## English and French building feedback

The shipped [English](../Localization/en/gameplay.json) and [French](../Localization/fr/gameplay.json) gameplay catalogs use these building feedback keys. The four direct labels contain no placeholders. `limit.reached` owns the existing `{category}` and `{limit}` placeholders.

| Key | English | French | Interpretation |
| --- | --- | --- | --- |
| `limit.constraints` | constraints | contraintes | Category inserted into `limit.reached` when the native constraint count is full. |
| `limit.builder` | building blocks | blocs de construction | Category inserted into `limit.reached` when the native builder-block count is full. |
| `builder.denied` | You're not allowed to create building blocks | Vous n’avez pas l’autorisation de créer des blocs de construction | Builder policy refused permission to create a block. This is not a numeric limit message. |
| `builder.refused` | Couldn't place that building block | Impossible de placer ce bloc de construction | The Builder tool could not complete placement. This wording does not identify which later placement check failed. |

[QA-230 evidence](QA/Queue.md) verified the four direct English and French lookups, exact placeholder names and both nested category substitutions through the project `LocalizedText` path with a phrase double. At limit 12 the verified French resolved strings were `Limite atteinte : contraintes (12)` and `Limite atteinte : blocs de construction (12)`.

That is offline resolver evidence, not native display evidence. Native message delivery, recipient-language selection, on-screen rendering, font coverage and fallback remain unverified. Do not report the two resolved samples as a live client observation. No English/French key, placeholder or direct wording mismatch remains in these four entries. Client still owns any wording adjustment discovered during native display verification.

## Offline building QA navigation

QA owns all permanent files under `ServerTests`. Contributors may run the existing checks and report evidence, but should hand missing permanent coverage to QA rather than editing these paths.

| Entry point | Evidence it provides | Evidence it does not provide |
| --- | --- | --- |
| [`ServerTests/Protection/Protection.csproj`](../ServerTests/Protection/Protection.csproj) | An isolated .NET 11 server harness linking the current PropProtection production sources to scene, connection, object, quota, clock and network doubles. Its checked-in cases cover ownership, grants, disconnect cleanup, copy and paste, model policy, hierarchy quota, burst accounting, builder placement, ropes, undo and the dedicated tool guards. | No running s&box scene, real assets, native physics, real network publication, actual timers, rendering or independent clients. Passing simulations are not dedicated-host evidence. |
| [`ServerTests/Protection/CheckCallers.ps1`](../ServerTests/Protection/CheckCallers.ps1) | Static source-order checks for 21 native caller boundaries, including spawners, paste, builder APIs and all eight tool entry points. It detects missing or reordered integration markers. | It does not compile or execute those callers and cannot prove callback behavior, rollback visibility or authority at runtime. |
| The `EngineDir` variant in [`Protection.csproj`](../ServerTests/Protection/Protection.csproj) | Isolated server compilation against installed Sandbox assemblies for the linked production surface. | A successful compile does not load a map, resolve packaged models, create joints, publish objects or exercise clients. |

From the project root, QA's documented offline entry commands are

```powershell
dotnet run --project ServerTests/Protection/Protection.csproj --artifacts-path <scratch> -c Release
pwsh -NoProfile -File ServerTests/Protection/CheckCallers.ps1
```

Use a unique writable scratch artifacts path outside game content. Do not sum static checks, simulations and compile results as if they were distinct gameplay scenarios.

Native acceptance remains separate and pending under LOCAL-ONLY. Follow the [private building checks](Configuration/BuildingModels.md#local-only-verification-boundary), the broader [building verification plan](Property/BuildingModels.md#verification-and-qa) and the [two-client runbook](QA/Runbook.md#one-pc-indexed-local-clients-qa-131) only after MAIN confirms network containment, two indexed local clients on this PC and distinct disposable DATA roots. MAIN owns editor controls. Do not use an advertised server, external environment or external account, and do not treat a private result as release evidence.

The pending private checks must still establish real asset resolution, physics and joints, callback order, timers, network and rollback visibility, preview alignment, recipient localization, reconnect behavior, mixed-owner attachment preservation and cleanup. In the building sources and guides, network `publication` means publishing a staged game object to connected clients. It does not authorize project publication or a public server launch.

## Legacy civilian limit migration

[Moved to the operator building limits guide.](Configuration/BuildingLimits.md#legacy-civilian-limit-migration)

### Worked quota migration

[Moved to the worked migration in the operator building limits guide.](Configuration/BuildingLimits.md#worked-quota-migration)

### Multi-player quota planning example

[Moved to the two-account example in the operator building limits guide.](Configuration/BuildingLimits.md#multi-player-quota-planning-example)

### Operator construction budget worksheet

[Moved to the worksheet in the operator building limits guide.](Configuration/BuildingLimits.md#operator-construction-budget-worksheet)

#### Mixed plan: Balloon capacity binds first

[Moved to the mixed Balloon example in the operator building limits guide.](Configuration/BuildingLimits.md#mixed-plan-balloon-capacity-binds-first)

## Operator note on world saves and building state

### Documented DarkRP behavior

The [project plan](Plan.md) keeps spawned builds temporary and keeps Sandbox world restore separate from player persistence. DarkRP profiles, balances, purchases, property grants, moderation records and transaction receipts use their own server persistence. The active building objects, protection ledger, temporary shares, trusted-builder grants, undo state, quota reservations and burst claims belong to the gameplay scene. Do not treat that temporary building state as profile data or as a durable DarkRP backup.

Map-specific building configuration is limited to fields supported by the main settings schema. The host applies defaults, then `darkrp/settings.json`, then the selected `darkrp/maps/<id>.json`. The shipped [Old town example](Configuration/Maps/old-town.json) sets `MaxProps` to 12 and disables `Modules.Building`. The [Harbor example](Configuration/Maps/harbor.json) changes delivery pay and disconnect grace only, so it inherits Building and MaxProps from the operator file. These IDs and files are illustrative. Follow the [map selection and override guide](Configuration/README.md#map-selection-and-overrides) and copy only intended fields into the server DATA path.

The model and burst policies are separate installation-wide files, not map override fields. Copy a shipped [model example](Configuration/BuildingModels.md#choose-a-policy) to `darkrp/building-models.json` or a shipped [burst example](Configuration/BuildingBurst.md#before-first-use) to `darkrp/building-burst.json`, then use its dedicated reload command. The documentation copies are not loaded automatically, and `rp_settings_reload` does not reload either policy.

### Native behavior not yet verified

No current project evidence establishes which native Sandbox world-save data includes placed objects, component state, ownership, constraints or undo history, or the order in which those values return relative to DarkRP scene systems. A native save or restore therefore must not be described as preserving DarkRP building ownership, grants, quotas or cleanup state. Treat native world restore as a separate operator workflow until a private local dedicated restore, reconnect, mixed-owner attachment and cleanup check records evidence on this PC. Simulated, paused-editor and native results remain separate.

## Path audit

All local Markdown links under `Docs` resolved when this index was added.

The older `Modules/PropProtection/...` shorthand in [the detailed building guide](Property/BuildingModels.md) now uses an explicit repository-relative source link. Its creation-boundary table and nearby native source references also link to their current paths under `Code`.

When adding documentation, prefer repository-relative links like the ones in this index. Avoid bare `Modules/...`, `Builder/...`, or `Spawner/...` paths unless the surrounding text states their base directory.
