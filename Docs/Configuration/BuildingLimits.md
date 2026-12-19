# Building limits migration and budgeting

This operator guide collects civilian construction limit migration, quota examples and capacity worksheets. Use the [building source guide](../BuildingLayout.md) for contributor navigation, previews and code ownership. These calculations describe documented host policy; they are not live capacity evidence.

## Legacy civilian limit migration

The approved local legacy reference does not define a civilian prop or tool-limit key set. Its editable [DarkRP settings file](../../.reference/DarkRPModification/lua/darkrp_config/settings.lua) contains `GM.Config.maxvehicles`, but that is a purchased-vehicle cap rather than a construction quota. No approved reference therefore supports a name-for-name conversion of old prop, constraint, wheel or other tool-limit fields. Do not copy legacy names into DarkRP Next JSON or assume they are aliases. Current JSON schemas reject unknown fields.

Migrate the intended behavior instead. These are the supported current controls.

| Legacy intent | Supported current control | Where it belongs | Migration rule |
| --- | --- | --- | --- |
| Cap all counted props owned by one account | `MaxProps` | `darkrp/settings.json` or a selected `darkrp/maps/<id>.json` override | Keep `Modules.PropProtection` enabled. The effective prop cap cannot exceed the native `sandbox.limit.props` value. |
| Cap the size of one new prop or paste | `MaxPropSize` (metres, 0 = no limit, up to 200) | `darkrp/settings.json` or a selected `darkrp/maps/<id>.json` override | A newly spawned or pasted root whose largest world-bounds edge is longer than this is refused with a short reason. Existing props stay. Keep `Modules.PropProtection` enabled. |
| Whether props can be broken by damage | `PropsTakeDamage` (default `false`) | `darkrp/settings.json` or a selected `darkrp/maps/<id>.json` override | `false` (default): players' builds can't be broken by damage, including their own; props tagged `drn_breakable` stay breakable. `true`: engine damage applies. |
| Charge for building | `PropSpawnCost` (0 = free, up to 100,000) | `darkrp/settings.json` or a selected `darkrp/maps/<id>.json` override | Money charged per spawned or pasted root, cash first then bank; 0 is free. A player who can't pay is refused ("You can't afford that.") and nothing is placed. |
| Wire links | `MaxWireLinks` (default 30, 0 to 500) | `darkrp/settings.json` or a selected `darkrp/maps/<id>.json` override | Signal wire links (buttons, thrusters, lights…) a player may have at once, counted on props they own; 0 turns wiring off. Links disappear with either prop. |
| Pause new civilian construction | `Modules.Building` | Main settings or selected map override | Set it to `false`. Existing authorized edits, removal, revocation and cleanup keep their separate rules. |
| Enable DarkRP ownership and the additional prop cap | `Modules.PropProtection` | Main settings or selected map override | Set it to `true`. This does not enable Building or override a stricter native category limit. |
| Cap a native construction category | `sandbox.limit.props`, `sandbox.limit.constraints`, `sandbox.limit.balloons`, `sandbox.limit.emitters`, `sandbox.limit.thrusters`, `sandbox.limit.hoverballs`, `sandbox.limit.wheels`, `sandbox.limit.cameras`, `sandbox.limit.lights` or `sandbox.limit.builder` | Native host game settings, as listed in [`LimitsSystem`](../../Code/GameLoop/LimitsSystem.cs) | There is no corresponding DarkRP JSON field for these category caps. Preserve each intended category separately. `-1` means unlimited and `0` denies that category. |
| Limit rapid placement or paste bursts | `MaxRoots` and `WindowSeconds` | Separate `darkrp/building-burst.json` | No approved legacy equivalent is documented. Count published top-level roots, not hierarchy descendants. |
| Restrict usable construction models | `Allowed` and `Blocked` | Separate `darkrp/building-models.json` | No approved legacy equivalent is documented. This filter is independent of quotas and `Blocked` wins. |

`DisconnectGraceSeconds` is cleanup timing, not a placement quota. `MaxProperties` is a property-ownership cap, not a prop cap. The legacy `GM.Config.maxvehicles` value must not be mapped to either one or to `sandbox.limit.vehicles` without a separate vehicle-policy decision.

### Worked quota migration

Suppose the old operator intent was: at most 30 counted props per player, at most 4 wheels and 20 constraints, with no more than 8 newly published roots in a rolling 10-second window.

1. Put the DarkRP-owned prop cap and required switches in server DATA at `darkrp/settings.json`:

   ```json
   {
     "MaxProps": 30,
     "Modules": {
       "Building": true,
       "PropProtection": true
     }
   }
   ```

2. Configure the native host game settings as `sandbox.limit.props = 30`, `sandbox.limit.wheels = 4` and `sandbox.limit.constraints = 20`. These are not fields in `darkrp/settings.json`. Other native categories retain their independently configured values.
3. Put the rate limit in server DATA at `darkrp/building-burst.json`:

   ```json
   {
     "MaxRoots": 8,
     "WindowSeconds": 10
   }
   ```

4. Run `rp_settings_preview`, review only the intended changes, then run `rp_settings_reload` and confirm both switches and `MaxProps` with `rp_settings_status`. Run `rp_building_burst_reload` separately and expect 8 roots per 10 seconds. Apply and verify the native category values through the host's local game settings workflow.

The resulting prop ceiling is the stricter of `MaxProps` and `sandbox.limit.props`. A wheel also needs room under the prop, wheel, constraint and burst controls that apply to its placement. Refused work does not consume a committed burst unit. The [main settings guide](README.md), [burst guide](BuildingBurst.md) and [model guide](BuildingModels.md) document validation and recovery. This example is a configuration translation, not live-host evidence.

### Compare effective MaxProps offline

Use the released [Compare-Settings.ps1](Compare-Settings.ps1) with explicit local copies before changing server DATA. It reads the shipped defaults and schema plus the files supplied on the command line. It does not write files, discover the loaded map or query a host.

From the project root in PowerShell 7, compare [Small city](Presets/small-city.json) with the [Old Town override](Maps/old-town.json):

```powershell
$d = './Docs/Configuration'
& "$d/Compare-Settings.ps1" -Base "$d/Presets/small-city.json" -Map "$d/Maps/old-town.json" |
    Format-Table
```

The expected comparison rows are:

```text
Key                    Default Base Effective Origin Changed
---                    ------- ---- --------- ------ -------
MaxProps                    50   20        12 Map       True
DisconnectGraceSeconds     180   90        90 Base      True
Modules.Building          True True     False Map       True
```

`MaxProps` is 20 after the Small city Base layer and 12 after the Old Town Map layer, so its origin is `Map`. Old Town also disables Building. `DisconnectGraceSeconds` remains 90 from Base because the map omits it. These are offline comparison results for the shipped files, not the active server snapshot and not live gameplay evidence.

As an omission cross-check, replace the map argument with [Harbor](Maps/harbor.json). Harbor does not contain `MaxProps`, so the expected MaxProps row is `Default 50`, `Base 20`, `Effective 20`, `Origin Base`, `Changed True`. Harbor's own changed rows are DeliveryPay 110 and DisconnectGraceSeconds 150 with `Origin Map`.

#### What the comparison does not resolve

The script compares only fields supported by `settings.schema.json`: the main integer settings and individual `Modules` switches. It deliberately does not produce a combined all-building limit.

| Separate input | Source of truth | Relationship to the comparison |
| --- | --- | --- |
| Native prop and tool categories | Host game settings such as `sandbox.limit.props`, `sandbox.limit.constraints`, `sandbox.limit.wheels` and the other categories listed above | `sandbox.limit.props` is read. With PropProtection enabled, the host lowers it to `MaxProps` when that is stricter (or sets it to `MaxProps` when the native value is `-1`), so `sandbox.limit.props` shows the effective cap; turning PropProtection off restores the operator's own value. The other native categories are not changed and remain independent gates. |
| Model eligibility | `darkrp/building-models.json`, documented in [BuildingModels.md](BuildingModels.md) | Not read or changed. Check and reload it separately with `rp_building_models_reload`. An allowed model does not override a quota. |
| Rolling root budget | `darkrp/building-burst.json`, documented in [BuildingBurst.md](BuildingBurst.md) | Not read or changed. Check and reload it separately with `rp_building_burst_reload`. Spare burst capacity does not override a prop or native category cap. |
| Active map and active snapshot | Dedicated host status and preview commands | Not discovered. The supplied `-Map` path is only the file the operator chose to compare. Use `rp_settings_status` and `rp_settings_preview` on the isolated host before any reload. |

In the Old Town output, `Modules.PropProtection` is absent because it remains at the shipped default `true`; use `-All` to display unchanged fields. The effective `MaxProps = 12` therefore participates in the additional prop cap, but `Modules.Building = false` blocks covered new construction before spare model, prop, category or burst capacity can approve it. No model-policy or burst-policy row should appear in this script's output. Putting their fields into main settings is unsupported and is rejected as an unknown setting.

### Multi-player quota planning example

Continue the example with two authenticated accounts. Both are governed independently by `MaxProps = 30`, `sandbox.limit.props = 30`, `sandbox.limit.wheels = 4`, `sandbox.limit.constraints = 20` and the 8-root rolling 10-second burst budget.

| Account before the request | Counted props | Wheels | Constraints | Unexpired burst units |
| --- | ---: | ---: | ---: | ---: |
| A | 26 | 3 | 18 | 6 |
| B | 29 | 4 | 4 | 1 |

The current dedicated wheel path contributes one wheel, one constraint and one published root. Native wheel prefabs carry renderer and collider models without a `Prop` component, so this example does not add a prop for the wheel.

- A can place that wheel. A remains at 26 props and moves to 4 wheels, 19 constraints and 7 burst units. A second identical wheel in the same window is refused because it would exceed A's wheel cap. The refusal leaves A's recorded counts and burst usage unchanged.
- B cannot place that wheel because B already has 4 wheels. A's unused capacity cannot be borrowed. B can instead publish one loose root containing one counted prop if its model and other checks pass. B then has 30 props and 2 burst units.
- After those two successful operations, A and B have 56 counted props between them. That sum is only a planning total for these two account ledgers. No documented `MaxSceneProps` or other shared DarkRP construction pool exists. World objects, objects attributed to other accounts and categories that overlap the same object are not represented by simply adding these rows.

Repeat the calculation for each authenticated account and for every category the proposed hierarchy contributes to. A successful request must fit all applicable per-account categories and the account's burst window at the same time. Do not multiply a per-account cap by expected player count and present the result as a guaranteed server-wide object maximum.

### Operator construction budget worksheet

Use this worksheet to turn locally observed demand into candidate limits. DarkRP Next does not document built-in construction telemetry or a shared scene-wide quota, so record observations manually from the private local workflow and keep each authenticated account separate. Do not infer a production population or capacity claim from simulated data.

| Worksheet input | Symbol | What to record |
| --- | --- | --- |
| Observed concurrently building accounts | `N` | Peak number of authenticated accounts that were actively creating during the observed interval. This is a planning input, not an enforced shared pool. |
| DarkRP prop cap | `D` | Effective `MaxProps` from the operator file and selected map override. |
| Native prop cap | `S` | Current `sandbox.limit.props`. Record `-1` as unlimited. |
| Native category cap | `C` | The relevant per-account native value, such as balloons, constraints, emitters or builder blocks. Keep one row per category. Record `-1` as unlimited. |
| Burst policy | `R / W` | `MaxRoots` roots over rolling `WindowSeconds`. |
| Observed account usage | `p`, `c`, `r` | For one account, record counted props, the chosen category count and unexpired burst units immediately before the planned work. Repeat for each account or use the highest observed row. |
| Planned operation cost | `dp`, `dc`, `dr` | Resolved prop nodes, chosen category objects and separately published roots added by the operation. Use `?` when the resolved hierarchy cost is not documented. |

Calculate one account at a time.

1. If `S = -1`, the effective prop cap is `P = D`. Otherwise `P = min(D, S)`.
2. Prop headroom after the request is `P - p - dp`. Category headroom is `C - c - dc` when `C` is finite. Burst headroom is `R - r - dr`.
3. A negative result in any applicable row refuses the request even when every other row has room. Zero means the request uses the final available slot. A failed transaction does not commit its burst units.
4. Resolve every `?` before relying on the worksheet. A direct one-prop root has `dp = 1` and `dr = 1`. A loose Balloon or Light has `dr = 1`; its resolved body still determines other hierarchy costs. A rope-mounted Balloon or Light has `dr = 2`. A paste has `dr` equal to its validated top-level root count, while its prop and category costs depend on the resolved contents.

For rough fleet planning, `N × P` is the sum of `N` independent per-account prop ceilings and `N × R` is the sum of their individual burst ceilings during one aligned window. Neither value is a server-wide guarantee or an enforced shared limit. Do not include world objects, other owners, unknown hierarchy contents or overlapping categories in those products. Keep desired operational headroom as an operator choice outside the formulas; the runtime does not reserve a percentage automatically.

#### Mixed plan: Balloon capacity binds first

This example is distinct from the wheel example because the native Balloon category is already full. One account has `D = 30`, `S = 30`, `sandbox.limit.balloons = 1` and `R / W = 8 / 10`. Immediately before the plan, it has `p = 22` counted props, `c = 1` Balloon and `r = 4` unexpired burst units.

The operator plans one direct one-prop root followed by one rope-mounted Balloon. The direct prop contributes `dp = 1` and `dr = 1`. The rope Balloon contributes `dc = 1` Balloon and `dr = 2` roots. Its resolved body prop cost is not fixed by this guide, so keep it as `x` rather than guessing.

| Check for the whole plan | Calculation | Result |
| --- | --- | --- |
| Props | `30 - 22 - 1 - x` | `7 - x`; unknown until the Balloon hierarchy resolves |
| Balloons | `1 - 1 - 1` | `-1`; the Balloon request is refused at the native Balloon cap |
| Burst | `8 - 4 - 1 - 2` | `1`; all three roots would fit in the current window |

The Balloon category is a known binding limit even though its body prop cost is still unknown. If the two operations are submitted separately, this worksheet does not make them atomic: the direct prop may commit its one prop and one burst unit before the later Balloon refusal. The failed Balloon must not commit its two burst units. Removing the existing Balloon or increasing the category cap removes that known blocker, but the operator must still resolve `x` and recheck the effective prop cap, models, ownership and every other applicable category before retrying.
