# Property groups for map operators

Copy `Examples/Addons/ClockLane` into a separate content project. The two groups illustrate a loft and a studio. The map ID `drn.old-town` and all four door keys are examples. Replace them with values verified against your map before deployment.

## Author the pack

1. Set a unique addon identity. Match `Metadata.ParentPackage` to the game release. The sample targets `local.darkrp_next`.
2. Give each group a distinct asset path. List the paths relative to `Assets` on separate lines in the manifest's `Resources` string.
3. Use exactly four public fields per `.drnprop` file. Keep ownership, permissions and prices separate.

```json
{
  "GroupId": "clocklane.loft",
  "MapId": "drn.old-town",
  "Title": "Clock Lane Loft",
  "DoorKeys": ["loft_stair", "loft_balcony"]
}
```

| Field | Rule |
| --- | --- |
| GroupId | Globally unique across mounted maps. Two dot-separated parts, each matching `[a-z][a-z0-9_]{0,31}`. |
| MapId | Use the same package ID or positive decimal Workshop ID as [map settings](../Configuration/README.md). Package IDs normalize to lowercase. Numeric IDs must fit an unsigned 64-bit integer without leading zeros. |
| Title | 1–80 UTF-16 units of plain text without surrounding whitespace, controls, line or paragraph separators, or angle brackets. |
| DoorKeys | At least one stable map-local key. Each matches `[a-z][a-z0-9_-]{0,63}`. Use permanent author-assigned identifiers independent of titles, coordinates and spawn order. |

Choose one map identity format for all packs targeting a map. The catalog cannot infer that a numeric Workshop ID and a package ID name the same map. Mixing them could conceal conflicting bindings. Keys can repeat on different maps. On one map, each key must appear exactly once across all listed bindings, including within a single group.

## Generate a group offline

Run [New-PropertyGroupPack.ps1](New-PropertyGroupPack.ps1) from the game root in PowerShell 7.4+ on Windows. Supply an existing, exclusive disposable folder on a fixed local drive. The example creates one under your temporary directory. First check that location is private, unlinked and outside game, installation and mount paths on this PC.

```powershell
$ErrorActionPreference = 'Stop'
$workspace = Join-Path ([IO.Path]::GetTempPath()) ("groups-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace | Out-Null
$fields = @{
    Workspace = $workspace
    GroupId = 'oakcourt.gallery'
    MapId = 'DRN.OLD-TOWN'
    Title = 'Oak Court Gallery'
    DoorKeys = @('gallery_front', 'gallery_side')
}
$folder = & ./Docs/Addons/New-PropertyGroupPack.ps1 @fields
$manifest = Get-Content -LiteralPath "$folder/oakcourt_groups.sbproj" -Raw | ConvertFrom-Json
if ($manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $manifest.Resources -cne 'oakcourt/groups/gallery.drnprop') { throw 'Check the manifest' }
$asset = Join-Path "$folder/Assets" $manifest.Resources
$group = Get-Content -LiteralPath $asset -Raw | ConvertFrom-Json
if ($group.GroupId -cne $fields.GroupId -or $group.MapId -cne 'drn.old-town' -or
    $group.Title -cne $fields.Title -or ($group.DoorKeys -join ',') -cne 'gallery_front,gallery_side') {
    throw 'Check the generated group'
}
$group
```

Expect two files under `oakcourt_groups`. The `local.oakcourt_groups` manifest lists one public group. The helper rejects a repeated key within the array and refuses an existing destination. Use a new workspace for revisions. It creates no scene markers or ownership records.

The [catalog](../../Code/Roleplay/Extensions/PropertyGroupCatalog.cs) checks the combined definitions. With both Clock Lane groups and Oak Court on `drn.old-town`, supply all six marker keys to `TryBindDoors`. Use the lowercase map ID returned in the asset. The lookup `FindDoor` accepts package case variants, while binding requires the canonical form.

| Offline change | Expected result |
| --- | --- |
| Repeat `gallery_front` in the input | The generator refuses the group. |
| Use Clock Lane's `loft_stair` in the gallery on the same map | The combined catalog rejects the duplicate key. |
| Give a distinct group on map `4100000001` the key `gallery_front` | Both definitions resolve on their own maps. Group IDs must still differ. |
| Supply only the gallery markers for the combined Old Town catalog | Binding fails with no partial result. |

Discard only the private workspace when finished. These checks cover metadata and key matching. They cannot verify physical placement.

## Place the Clock Lane markers

Use a map you control with four distinct door objects. The sample supplies metadata only. It uses the illustrative package ID `drn.old-town`. For another map, update both resources to the host's chosen canonical ID before binding.

1. In the map editor, select the door object and add **DarkRP Next → Property Door Marker**. Set **Door Key** (`DoorKey`) explicitly. The default is empty.
2. Place exactly one marker per intended door. For repeated prefab instances, assign the key on each instance. Leave unrelated doors unmarked.
3. Save and reopen the map. Verify all four values against the table and check that duplicating a door has not copied a key onto another target.

| Door | DoorKey | Expected group |
| --- | --- | --- |
| Loft stairs | `loft_stair` | `clocklane.loft` |
| Loft balcony | `loft_balcony` | `clocklane.loft` |
| Studio entrance | `studio_front` | `clocklane.studio` |
| Studio yard | `studio_yard` | `clocklane.studio` |

The marker stores only the public key. It cannot lock, unlock, sell or grant access. Keep the key stable when changing the door's label or appearance.

## Validate and recover

After mounts finish, call `PropertyGroupCatalog.TryDiscover(out var catalog, out var error)`. For a supplied resource set use `TryBuild(resources, out catalog, out error)`. Invalid data rejects the entire candidate and returns a null catalog. Fix the reported group or duplicate door before retrying. An empty set succeeds, so check required mounts separately. Groups and door keys use ordinal order and are copied into read-only lists.

- `catalog.FindDoor(mapId, doorKey)` returns the current binding or null. For the sample, `drn.old-town` and `studio_front` should identify `clocklane.studio`.
- `catalog.Resolve(mapId, groupId, doorKey)` preserves all supplied IDs. Omit the key for a whole-group reference. A missing group, wrong map or reassigned door returns a null `Definition`. Preserve the original record and leave it inactive. Never transfer saved rights by looking up a replacement group with the same key.
- Restore the original binding and resolve the saved IDs against a fresh snapshot. If the move was intentional, arrange a separate reviewed migration. Keep group IDs stable when changing titles.

## Resolve a single map

After discovery, pass the complete sequence of marker keys from the active map to the catalog. This example uses the sample keys in arbitrary order.

```csharp
var keys = new[] { "studio_yard", "loft_stair", "studio_front", "loft_balcony" };
if ( !catalog.TryBindDoors( "drn.old-town", keys, out var bindings, out var errorText ) )
{
    Log.Warning( errorText );
    return;
}
```

The resolver requires an already canonical lowercase package ID or a canonical numeric Workshop ID. Pass one unmodified key per marker. Trimming, normalizing or deduplicating keys can hide map errors. Each returned `PropertyDoorBinding` contains `DoorKey` and `Group`, ordered by ordinal group ID then door key. The read-only result contains only the selected map. Failure returns false, an empty list and a diagnostic.

The host must verify the trusted origin and physical identity of every scene target separately. Two distinct keys on one physical door cannot be detected from strings. Reject that setup before enabling access. On a map change, invalidate old scene references before resolving again. On failure, leave access inactive and keep saved references for recovery. Successful metadata resolution alone grants no permissions.

## Inspect a ClockLane door in either language

Compile this example with [PropertyActions](../../Code/Roleplay/Api/PropertyActions.cs), [directory browsing](../../Code/Roleplay/Api/PropertyActions.Directory.cs) and [localized inspection](../../Code/Roleplay/Api/PropertyActions.Inspection.cs). Bind the callbacks once per menu visit and run them only on a player click.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class ClockLaneInspection
{
	public static void AddButtons( Action<string, Action> addButton )
	{
		addButton( "Property directory", () => PropertyActions.TryBrowseProperties( 1, french: false ) );
		addButton( "Annuaire immobilier", () => PropertyActions.TryBrowseProperties( 1, french: true ) );
		addButton( "Inspect door", () => PropertyActions.RequestInspection( french: false ) );
		addButton( "Inspecter la porte", () => PropertyActions.RequestInspection( french: true ) );
	}
}
#endif
```

For this two-group exercise, the operator can enable the [map directory](../Configuration/property-directory.schema.json) by copying the [ClockLane policy](../Configuration/property-directory.example.json) to private `darkrp/property-directory/drn.old-town.json` and setting `Enabled` to `true`. Keep that file outside the addon. Click **Property directory** or **Annuaire immobilier** for page one. Pages 1–8 each hold up to four entries. Keep the exact group IDs in the operator file even if the directory shows localized labels. A listing tells you nothing about vacancy or access. It never selects a door or starts a purchase.

With the [ClockLane fixture](#clocklane-dedicated-fixture) active, aim at the door marked `loft_stair`. Click **Inspect door**, wait for the private reply, then click **Inspecter la porte** while still aiming at that door. Check for `clocklane.loft` in both replies. A localized title can differ. The client sends only the language choice and the host resolves the door each time. Neither button claims property, changes rights or sets a price. Existing callers can keep `PropertyActions.RequestInspection()` for the original inspection route.

### Filter ClockLane by price

Compile this client example with [property budget browsing](../../Code/Roleplay/Api/PropertyActions.Budget.cs) and the directory API above. Create one instance per menu visit. Bind an integer field to `Maximum` and the language picker to `French`. Editing either field sends nothing.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public sealed class ClockLaneBudget
{
	public int? Maximum { get; set; }
	public bool French { get; set; }

	public void AddButtons( Action<string, Action> addButton )
	{
		addButton( "Apply maximum", () =>
		{
			if ( Maximum is int limit ) PropertyActions.TryBrowseBudget( limit, 1, French );
		} );
		addButton( "Clear maximum", () => Maximum = null );
		addButton( "Read full directory", () => PropertyActions.TryBrowseProperties( 1, French ) );
	}
}
#endif
```

With the [sample prices](../Configuration/property-prices.example.json) and both groups in the directory, enter 12500 and click **Apply maximum**. The loft matches at the ceiling. Try 12499 to exclude it. The studio has no listed price and stays out of both filtered reads. A blank or nonpositive maximum sends nothing.

**Clear maximum** clears only the local field. Click **Read full directory** separately for unfiltered page one under the operator’s policy. With [priced-only mode](../Configuration/property-directory.priced.example.json), the unpriced studio stays hidden even after clearing the maximum. Neither action inspects a door, reserves it or requests a purchase.

## ClockLane dedicated fixture

Use [ClockLaneDoors.Server.cs](../../Examples/Addons/Compiled/ClockLaneDoors.Server.cs) in a private, isolated host build with `SERVER` defined. It installs temporary [PropertyDoorMarker](../../Code/Roleplay/Extensions/PropertyDoorMarker.cs) components only. It has no startup hook, title provisioning, payment or access writes.

1. Mount [ClockLane](../../Examples/Addons/ClockLane/clocklane_groups.sbproj) with both group resources and load a trusted launch map named exactly `drn.old-town`. The pack supplies no map geometry. The fixture deliberately rejects aliases, different casing and multiple loaded launch maps.
2. Supply four distinct active objects beneath the launch root. Each must be the actual object hit by the host eye trace. Verify the physical assignments yourself. The helper cannot distinguish two valid objects passed in reverse order. Keep all four free of existing markers, including disabled markers, and remove any other active property bindings from the test scene before setup.
3. After mounts finish, call from a trusted scene owner on the dedicated game thread. Keep the successful handle in a field.

```csharp
private System.IDisposable doors;

private bool AttachDoors( Sandbox.Scene scene, Sandbox.GameObject stair, Sandbox.GameObject balcony,
    Sandbox.GameObject front, Sandbox.GameObject yard )
{
    if ( doors != null ) return false;
    return CityExamples.ClockLaneDoors.TryAttach( scene, stair, balcony, front, yard, out doors );
}

private void DetachDoors()
{
    doors?.Dispose();
    doors = null;
}
```

| Argument | Exact marker | Group | Example inspection |
| --- | --- | --- | --- |
| stair | `loft_stair` | `clocklane.loft` | Configured price $12500 |
| balcony | `loft_balcony` | `clocklane.loft` | Configured price $12500 |
| front | `studio_front` | `clocklane.studio` | No listed price |
| yard | `studio_yard` | `clocklane.studio` | No listed price |

4. In separate test DATA, start with `{}` in `darkrp/settings.json`. Put the [one-title settings](../Configuration/Maps/clocklane-one-title.json) at `darkrp/maps/drn.old-town.json` and [prices](../Configuration/property-prices.example.json) at `darkrp/property-prices/drn.old-town.json`. Run `rp_settings_reload`, check `rp_settings_status` for Characters, Economy, Property and a cap of one, then run `rp_property_refresh`. Expect four bound doors. With two distinct accounts and ready, spawned characters, aim within 110 units and run `rp_property` at each door. Verify private results against the table. Leave at least 0.25 seconds between requests per account.
5. Call `DetachDoors()` before hotload or scene exit. Only the components created by this handle are removed. Old targets must stop resolving. For a clean removal retire the price entries and pack as well, then refresh. A refresh with groups still mounted and missing markers can fail. Reinstall with a fresh handle and refresh before reuse.

### Two buyers and revocation

See [DoorActions](DoorActions/README.md) for a compiled read-only example that checks use and lock independently on the current connection and exact door.

**Vacant loft.** Sales remain inactive. Use the isolated host reservation harness described in [property checks](../Configuration/PropertyPrices.md) with a recovered vacant loft, two accounts below the ownership cap and at least 12,500 spendable each. Have A aim at the stair and reserve first. While A holds the group, B must fail at the balcony. Release A's hold and retry B, then reverse the order. Neither studio door should reserve. Verify unchanged balances, title history and access. A missing title record is insufficient evidence of vacancy.

**Owned loft.** Use a separate recovered test title owned by A. With B online, have A aim at the stair and run `rp_access <B SteamID64> use grant`. Confirm with `rp_access_confirm <code>` on the same door within 30 seconds. Repeat for `lock` with a fresh code. Check both rights at the balcony through the host access check. Disconnect B, repeat the preview and confirmation using `use revoke`, then reconnect B. Use must be denied while lock remains granted. Revoke lock separately and verify both denials after restart. A nonowner, stale code or confirmation on another door must fail.

Record the map build, trace targets, binding count, two-account results and recovery evidence. Fixture compilation and simulated bindings cannot establish live collider identity, settlement or durable recovery.

## QA cases

| Reproduction | Expected result |
| --- | --- |
| Reverse the four example keys, then change the input array after success | Same four bindings in the same order. Prior result remains unchanged. |
| Omit `loft_stair`, repeat `studio_front`, or add `extra` in separate runs | Each run rejects the entire set. No partial bindings. |
| Use a blank key, `Studio_front`, or a trailing space | Reject without repairing the input. |
| Supply `DRN.OLD-TOWN`, an empty marker set, or an unknown map | Reject. Never fall back to a previous map. |
| Give a second group on map `4100000001` the single key `studio_front` | Resolving that numeric map with its single marker returns only the second group. Resolving Clock Lane still requires four markers. |
| Remove the pack or move a saved door to another group | The original saved reference stays unresolved. Restore the original binding and resolve again to recover it. |
| Save, reopen, reconnect and change maps in the integrated host | Verify stable keys and no stale target or access reuse. Confirm failure leaves saved records intact. |

Scene placement, lifecycle integration, persistence and live Workshop loading require separate verification.
