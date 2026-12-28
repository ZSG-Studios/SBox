# Building burst limits

The dedicated host reads `darkrp/building-burst.json` under `FileSystem.Data` at scene initialization. Direct props, mounted models, duplicator pastes, new tool placements, builder blocks and dedicated world entity prefabs share one rolling budget per authenticated account. The [model filter](BuildingModels.md), Building switch, permissions and ownership quotas remain independent.

## Before first use

This is a dedicated-server policy. Put the file in the server DATA root as `darkrp/building-burst.json`. Client files and preview state do not configure it. Confirm `Modules.Building = enabled` with `rp_settings_status` before testing new covered placement. The [module check guide](ModuleChecks.md#ownership-and-building) lists the separate Building and PropProtection effects.

`MaxRoots` is the number of top-level network roots one authenticated account may publish during a rolling interval. `WindowSeconds` is that interval in whole seconds. Descendants do not add burst charges, but they still count toward their applicable hierarchy quotas. Native tool limits, the additional `MaxProps` limit from PropProtection and the [model policy](BuildingModels.md) can each refuse an operation even when burst capacity remains.

| Field | Default | Inclusive bounds |
| --- | ---: | ---: |
| MaxRoots | 50 roots per authenticated account | 1–1,000 |
| WindowSeconds | 5 seconds, rolling | 1–60 |

Use the [default example](building-burst.example.json), [smaller budget](building-burst.small.json) or [schema](building-burst.schema.json). The default example exactly matches the runtime defaults. The smaller example changes the budget to 8 roots over 10 seconds. Copy one example to the server DATA path above rather than editing the shipped documentation copy.

## Compare a candidate offline

Use the released [Compare-BuildingBurst.ps1](Compare-BuildingBurst.ps1) with two explicit local files. From the project root in PowerShell 7, compare the shipped default policy with the smaller policy:

```powershell
$d = './Docs/Configuration'
& "$d/Compare-BuildingBurst.ps1" -Before "$d/building-burst.example.json" `
    -Candidate "$d/building-burst.small.json" | Format-Table
```

The expected rows are:

```text
Key           Default Before Candidate Changed
---           ------- ------ --------- -------
MaxRoots           50     50         8    True
WindowSeconds       5      5        10    True
```

`MaxRoots` is roots per authenticated account within one rolling window. `WindowSeconds` is the window duration in whole seconds. The default policy is therefore 50 roots per account over 5 seconds, while the smaller candidate is 8 roots per account over 10 seconds. Both paths are required. An omitted field uses its built-in default, so a local candidate containing `{}` compares as 50 and 5.

### Comparison boundary

The comparer reads two complete local policy candidates. It does not read server DATA, discover the active scene or inspect the running policy. It also does not read current per-account charges, pending reservations, individual expiry deadlines or the host real-time clock. `Changed = True` means only that the two local effective policy values differ; it does not mean an account currently has capacity.

The script never writes either input, copies a candidate into `darkrp/building-burst.json` or runs `rp_building_burst_reload`. To apply a reviewed candidate, update the server DATA file separately, run the reload command on the isolated host and confirm its success message. Existing committed charges keep their original deadlines, so even a successful reload does not make the comparison a current-usage report.

Main `MaxProps`, `Modules.Building`, `Modules.PropProtection`, native `sandbox.limit.*` categories and [model eligibility](BuildingModels.md) remain outside this comparison. Use [Compare-Settings.ps1](Compare-Settings.ps1) for local main-settings layers and the [building limits guide](BuildingLimits.md#what-the-comparison-does-not-resolve) for their relationship. Neither comparison proves that a model, quota or account can place an object on a running host.

## Effective settings examples

The table below applies the documented order of built-in defaults, operator settings, then one selected map override. It assumes the separate [default burst example](building-burst.example.json) is installed. The linked presets and map files are examples to copy into server DATA. The host does not load them from `Docs` by filename.

| Operator settings | Selected map override | MaxProps | Disconnect grace | Building | Burst budget |
| --- | --- | ---: | ---: | --- | --- |
| [Built-in defaults](settings.example.json) | None | 50 | 180 seconds | enabled | 50 roots / 5 seconds |
| [Small city](Presets/small-city.json) | None | 20 | 90 seconds | enabled | 50 roots / 5 seconds |
| [Small city](Presets/small-city.json) | [Old town](Maps/old-town.json) | 12 | 90 seconds | disabled | 50 roots / 5 seconds |
| [Small city](Presets/small-city.json) | [Harbor](Maps/harbor.json) | 20 | 150 seconds | enabled | 50 roots / 5 seconds |

All four examples leave PropProtection enabled. Old Town's configured `MaxProps` remains 12, but disabled Building blocks covered new placement before spare prop or burst capacity can approve it. Harbor does not set MaxProps or Building, so both inherit from Small city. Replacing the burst file with the [smaller budget](building-burst.small.json) changes only the final column to 8 roots per 10 seconds for every row. Main settings and map overrides never replace the separate burst policy.

## Count the operation

| Dedicated creation path | Burst charge on success |
| --- | --- |
| Direct prop or mounted model | One root |
| [New wheel](BuildingModels.md#wheel-placement) with its joint anchor | One root. Wheel and constraint limits apply separately. An authorized settings edit costs zero. |
| Button, Camera, Emitter, Hoverball or Thruster | One root per new placement. Tool and constraint limits still apply where relevant. |
| Balloon or Light | One root loose. A rope placement requires two free units for the body and anchor together, including rigid balloons. |
| Catalog blocks, builder tool placement and dedicated `BuilderProp.Spawn` or `BuilderProp.Create` | One root and a separate builder block quota check |
| Duplicator paste | One per top-level object, including disabled roots. The whole paste must fit. |
| World entity or mounted prefab placed from the menu or placement tool | One per successful single-root clone |
| Entity spawner component triggered manually, by host signal or by timer | One per successful single-root clone against the responsible account |

A prefab with three qualifying prop objects consumes **one burst slot and three prop quota slots**. Disabled descendants are included in hierarchy checks. Multiple Prop components on one object each need model approval under restrictions, but that object counts once toward the prop quota. Other object limits still apply. See [existing edits and new placements](BuildingModels.md#dedicated-construction-tools) for tool-specific rules. Tracking after publication does not charge the burst budget again.

With the smaller example, six recent roots leave room for two more. A three-root paste fails without consuming either remaining slot. One rope-mounted Light or Balloon can still fit. With just one slot free, the rope placement fails and a loose body can still fit if other limits allow.

## Operator FAQ

### Why can one placement use one burst slot but several prop slots?

Burst accounting counts separately published top-level roots. Hierarchy quotas inspect the objects inside each root. For example, one prefab root containing three qualifying prop objects costs one burst unit and three prop quota slots. A second Prop component on one of those same objects needs model approval but does not create a fourth prop slot. Native category limits, such as constraints or building blocks, are counted independently.

### How does the rolling window count a mixed burst?

With `MaxRoots` 8 and `WindowSeconds` 10, a one-root prop at second 0, a two-root rope placement at second 2 and a three-root paste at second 4 use six burst units. Two remain. The first unit expires at second 10, the rope units at second 12 and the paste units at second 14. Each committed charge keeps its own deadline. Deleting an object, reconnecting or reloading the policy does not refund it. A refused operation consumes no unit after rollback.

### Why might the player see a different limit name?

`root`, `hierarchy quota` and `burst unit` are operator accounting terms. Native player messages name the category that stopped placement, such as `props`, `constraints` or `building blocks`. The French prop category is `objets`. The host does not present one combined building total, so check the model policy, burst budget and each applicable category limit separately when diagnosing a refusal.

For capacity planning with more than one player, use the [two-account worked example](BuildingLimits.md#multi-player-quota-planning-example). It keeps per-account prop, native category and burst ledgers separate and explains why their sum is not a documented shared scene cap.

## Apply limits

Run `rp_building_burst_reload` on the dedicated host after edits. For the smaller example, expect `Building burst limit loaded. 8 roots per 10 seconds.` Neither `rp_building_models_reload` nor `rp_settings_reload` reads this file.

A missing initial file uses defaults. **An unreadable or malformed first load pauses covered creation** until a successful reload. If the host reports `Keeping previous building burst limits.`, the last successful budget remains in force.

| Warning for `darkrp/building-burst.json` | Operator action |
| --- | --- |
| `Cannot read` | Check server read access to the DATA file and directory. |
| `Invalid` | Check JSON syntax, exact field names and the bounds above. Each optional field accepts one plain integer. Reject unknown or repeated keys. Omitted fields use defaults. |
| `Missing` | Restore the previously loaded file or save `{}` to return to 50 roots per 5 seconds. Deletion after loading a file keeps the previous budget. |

Run `rp_building_burst_reload` again and verify the reported limits. Resetting limits leaves existing charges on their original expiry schedule.

## Component ownership and timers

A manual [entity spawner](../../Code/Game/Entity/EntitySpawnerEntity.cs) request uses the authenticated caller. A timer or host signal resolves the original spawning account from the host’s spawn record. The current ownership record must agree. An untracked or ownerless spawner, an offline account or a changed owner blocks automation. The host never substitutes itself or a nearby player.

The connection must still be current and the matching player object must be valid in the active scene and owned by that connection. The component rechecks these conditions and the chosen prefab through publication. Disconnecting during creation invalidates that attempt. After reconnect, wait for ownership and the player to be restored, then use a fresh request. Previous committed charges still count for that account.

The component also enforces `MaxEntities` for its own surviving creations. Once a configured attempt passes that cap check, the component resets its timer before checking the caller and budget. A denied attempt can therefore delay automatic retry until the next `SpawnInterval`, even though it spent no burst slot. Timer expiry never overrides quota, policy or ownership checks.

## Quotas and rollback

The server reserves the entire root count before quota reservation and creation. Pending roots count even during nested callbacks. The same component ignores reentrant requests. A separate spawn for that account cannot reuse its last reserved slot. A rejected nested attempt alone does not cancel an otherwise valid outer spawn. The [model checks](../Property/BuildingModels.md), Building switch, permissions and separate spawn quotas must also pass. Free burst capacity cannot override a full quota. Waiting for the window to expire does not free an occupied prop slot.

The host checks the actor, policy and actual roots again before committing. A failed quota check, changed owner, replaced policy or failed settlement rejects the batch. Cleanup restores attachments, removes created roots and releases uncommitted reservations. An uncommitted component attempt adds no tracked success, undo or post-spawn event. Retry with a new request after cleanup. A rejected policy reload keeps the previous snapshot, so it does not by itself invalidate pending work.

Committed charges expire at their original deadlines even after deletion, reconnect or reload. Lowering the cap can block new work until charges expire. New commits use the new window. A new scene starts with an empty budget.

## Dedicated verification

1. Load the smaller example with spare quota. Create six roots, then try a three-root paste before expiry. Expect no partial paste. A two-root paste should still fit. Another account has its own eight-root budget.
2. Reconnect before expiry. Deleting a root should free its occupied slot without refunding the burst charge. A charge committed at second 10 expires at second 20.
3. Test a mixed paste with a blocked nested model, a full quota and a successful policy replacement during creation separately. Check both clients for leftover objects and verify the next allowed operation has the expected quota and budget. Repeat with a rejected reload. Dedicated rollback and visibility checks remain pending.

### Last slot and timed retries

For a separate last-slot test, temporarily use `{"MaxRoots":2,"WindowSeconds":10}` and run `rp_building_burst_reload`. This is a tighter limit than the supplied eight-root example. Start with no recent charges and enough hierarchy quota.

1. Create one direct prop. While a multi-prop prefab holds the remaining slot, attempt a nested one-root paste for the same account. The paste must fail. Let the prefab finish and verify no third operation fits before expiry.
2. In fresh trials, force publication failure, replace the burst policy during placement or disconnect the owner. Expect no surviving clone, no new undo entry and no lost slot after cleanup. Preserve any pre-existing attached objects. Reconnect if needed and retry before the first charge expires. A malformed reload instead retains the old policy and should allow an otherwise valid placement to finish.
3. Repeat through a mounted prefab and a component timer. Check ownerless and mismatched owners, then restore the original owner and matching player. Allow the next timer interval. Confirm one successful clone costs one slot, including after post-spawn tracking. Check the observer for transient objects during rollback.
4. Start a fresh two-slot window with one free balloon or light slot. In an isolated fixture, refuse the body after its rope anchor publishes. Expect no surviving anchor, charge or undo. Retry immediately with the same target. Expect two burst units consumed and one undo on success. Restore the original budget and run `rp_building_burst_reload`. Allow old charges to expire before comparing results.
