# Shop product metadata

Copy `Examples/Addons/PaperMill` into a separate addon project. Give the project a unique identity, update the asset paths and newline-separated `Resources` entries together, and set `Metadata.ParentPackage` to the game package. The sample targets `local.darkrp_next`.

The optional [PaperMillVendor companion](Vendors.md) groups approved product IDs for map displays. The host retains purchase and inventory authority.

A `.drngood` file describes a public product.

```json
{
  "SchemaVersion": 1,
  "ProductId": "papermill.notebook",
  "DisplayName": "Pocket notebook",
  "Description": "A stitched notebook with a blue paper cover and blank pages."
}
```

Keep IDs stable across renames. Each of the two dot-separated parts matches `[a-z][a-z0-9_]{0,31}`. Use plain text with no surrounding whitespace, control characters, line or paragraph separators, or angle brackets. Both fields are required. Display names allow 64 UTF-16 units and descriptions allow 256.

## Generate one inventory item offline

For a complete food pack exercise, run the four blocks in this section in order. Generate the public plum, compare a separate [private food proposal](#compare-a-private-food-proposal), change the label, then [change the product ID](#change-the-product-id). Keep the workspace until the final check. This exercise has no gameplay effects.

Run [New-ProductPack.ps1](New-ProductPack.ps1) from the game root in PowerShell 7.4+ on Windows. Supply an existing, exclusive disposable folder on a fixed local drive. The example creates that workspace under your temporary directory. First check that the path is private, unlinked and outside the game, installation and mount folders on this PC.

```powershell
$ErrorActionPreference = 'Stop'
$workspace = Join-Path ([IO.Path]::GetTempPath()) ("goods-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace | Out-Null
$fields = @{
    Workspace = $workspace
    ProductId = 'riverbasket.plum'
    DisplayName = 'Purple plum'
    Description = 'A plum in a paper wrapper.'
}
$folder = & ./Docs/Addons/New-ProductPack.ps1 @fields
$manifest = Get-Content -LiteralPath "$folder/riverbasket_goods.sbproj" -Raw | ConvertFrom-Json
if ($manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $manifest.Resources -cne 'riverbasket/products/plum.drngood') { throw 'Check the manifest' }
$asset = Join-Path "$folder/Assets" $manifest.Resources
$product = Get-Content -LiteralPath $asset -Raw | ConvertFrom-Json
if ($product.SchemaVersion -ne 1 -or $product.ProductId -cne $fields.ProductId -or
    $product.DisplayName -cne $fields.DisplayName -or $product.Description -cne $fields.Description) {
    throw 'Check the product'
}
$product
```

Expect exactly two files under `riverbasket_goods`. The manifest identifies `local.riverbasket_goods`. The asset describes `riverbasket.plum` using the same four fields as [Orchard Tray](#optional-food-inventory-example). No prices, approvals, effects or scripts are included. The copy exercise gives nobody an item.

The first ID part determines the destination. Running again with the same prefix in this workspace must fail without overwriting the first pack. For revisions use a new workspace and keep the original product ID. Windows device names receive a leading underscore in asset paths only. Use the manifest's `Resources` path to locate the file.

### Compare a private food proposal

Continue in the same session after [generating the plum](#generate-one-inventory-item-offline). This is an offline comparison of an optional [operator setting](../Configuration/FoodApprovals.md#compare-two-approval-files-offline). Keep the two private files in a sibling directory outside `$folder`. The example uses 15 as an illustrative value. No host reads these files during the exercise.

```powershell
$inventory = './Docs/Addons/Get-PackInventory.ps1'
$row = & $inventory -Project "$folder/riverbasket_goods.sbproj"
if ($row.ResourceType -cne 'Product' -or $row.ContentId -cne 'riverbasket.plum' -or
    $row.Path -cne $manifest.Resources) { throw 'Check the inventory' }
$privateDir = Join-Path $workspace 'operator'
New-Item -ItemType Directory -Path $privateDir -ErrorAction Stop | Out-Null
$empty = Join-Path $privateDir 'before.json'
$proposal = Join-Path $privateDir 'food-approvals.json'
'{}' | Set-Content -LiteralPath $empty -Encoding utf8
'{"riverbasket.plum":15}' | Set-Content -LiteralPath $proposal -Encoding utf8
$compareFood = './Docs/Configuration/Compare-FoodApprovals.ps1'
& $compareFood -Before $empty -Candidate $proposal -Definitions @($asset)
& $compareFood -Before $proposal -Candidate $empty -Definitions @($asset)
```

Expect `riverbasket.plum` with `Added`, candidate 15 and `Present`, then `Removed` with a blank candidate and `Present` when comparing back to the empty policy. [Compare-FoodApprovals.ps1](../Configuration/Compare-FoodApprovals.ps1) checks exact IDs in the supplied files. It cannot establish catalog eligibility, consumption or live readiness.

### Rename the label and check a missing definition

Generate another copy in a fresh revision folder. Keep the same ID and private proposal. Supply one definition at a time.

```powershell
$revision = $fields.Clone()
$revision.Workspace = Join-Path $workspace 'revision-2'
New-Item -ItemType Directory -Path $revision.Workspace -ErrorAction Stop | Out-Null
$revision.DisplayName = 'Market plum'
$revisedFolder = & ./Docs/Addons/New-ProductPack.ps1 @revision
$renamedAsset = Join-Path "$revisedFolder/Assets" $manifest.Resources
$renamed = Get-Content -LiteralPath $renamedAsset -Raw | ConvertFrom-Json
if ($renamed.ProductId -cne $product.ProductId -or $renamed.DisplayName -cne 'Market plum' -or
    $renamed.Description -cne $product.Description -or $renamed.SchemaVersion -ne 1) { throw 'Check the revision' }
& $compareFood -Before $proposal -Candidate $proposal -Definitions @($renamedAsset)
& $compareFood -Before $proposal -Candidate $proposal -Definitions @()
& $compareFood -Before $proposal -Candidate $proposal -Definitions @($asset)
```

All three rows should show `Unchanged` because the private value stays at 15. Check `Definition` separately. Expect `Present` for Market plum, `Missing` for the empty array and `Present` after restoring Purple plum. The comparison cannot validate the label itself.

### Change the product ID

Keep the original label and description. Change only the ID in a fresh project copy. Use its [inventory](Get-PackInventory.ps1) path because the new ID changes the filename.

```powershell
$alternate = $fields.Clone()
$alternate.Workspace = Join-Path $workspace 'revision-3'
New-Item -ItemType Directory -Path $alternate.Workspace -ErrorAction Stop | Out-Null
$alternate.ProductId = 'riverbasket.purple_plum'
$changedFolder = & ./Docs/Addons/New-ProductPack.ps1 @alternate
$changedRow = & $inventory -Project "$changedFolder/riverbasket_goods.sbproj"
if ($changedRow.ContentId -cne $alternate.ProductId) { throw 'Check the new product ID' }
$changedAsset = Join-Path "$changedFolder/Assets" $changedRow.Path
& $compareFood -Before $proposal -Candidate $proposal -Definitions @($changedAsset)
& $compareFood -Before $proposal -Candidate $proposal -Definitions @($asset)
```

The first call shows `riverbasket.plum` as `Unchanged` and `Missing`. Its private value still exists. The new `riverbasket.purple_plum` is `Unapproved` and `Present`. The second call restores the original match without editing the policy. Keep the original ID for a rename. If retiring an item, review the old key for removal and evaluate any replacement separately under [Food approvals](../Configuration/FoodApprovals.md). Discard the disposable workspace when finished.

## Optional food inventory example

Orchard Tray uses ordinary inventory product metadata. The [manifest](OrchardTray/orchardtray_goods.sbproj) lists the [apple](OrchardTray/Assets/orchardtray/products/apple.drngood) and [pear](OrchardTray/Assets/orchardtray/products/pear.drngood) relative to `Assets`. Leave prices, holding limits and gameplay effects out of the files. No vendor or script is required.

For private host setup and recovery, see the [Red apple operator walkthrough](#red-apple-operator-walkthrough). The following copy exercise checks only the public files.

From the game root in PowerShell 7, copy [Orchard Tray](OrchardTray) to private scratch on this PC. Use a temporary directory outside the checkout, installation and mount paths. Run the next check in the same session.

```powershell
$ErrorActionPreference = 'Stop'
$exercise = Join-Path ([IO.Path]::GetTempPath()) ("orchard-" + [guid]::NewGuid().ToString("N"))
Copy-Item -LiteralPath ./Docs/Addons/OrchardTray -Destination $exercise -Recurse
Set-Location -LiteralPath $exercise
```

### Check and remove Orchard Tray offline

In PowerShell 7, start in that disposable folder. This checks the example's parent, resource list and exact IDs. It reads local files only.

```powershell
$ErrorActionPreference = 'Stop'
$pack = Get-Content ./orchardtray_goods.sbproj -Raw | ConvertFrom-Json
$paths = @('orchardtray/products/apple.drngood', 'orchardtray/products/pear.drngood')
if ($pack.Type -cne 'addon' -or $pack.Schema -ne 1 -or
    $pack.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $pack.Resources -cne ($paths -join "`n")) { throw 'Check Orchard Tray manifest' }
foreach ($path in $paths) {
    $item = Get-Content -LiteralPath "./Assets/$path" -Raw | ConvertFrom-Json
    $id = 'orchardtray.' + [IO.Path]::GetFileNameWithoutExtension($path)
    if ($item.SchemaVersion -ne 1 -or $item.ProductId -cne $id) { throw "Check $path" }
    "$id — $($item.DisplayName)"
}
```

Expect `orchardtray.apple — Red apple` then `orchardtray.pear — Green pear`. Temporarily give the pear the apple ID. Expect rejection on the pear path. Restore the original ID and repeat. This checks the sample layout only. Full catalog validation also checks text and collisions across providers.

For a catalog rehearsal, pass both definitions to `ProductCatalog.TryBuild` with only `orchardtray.apple` approved. Expect the apple alone. Rebuild with no approvals, then with no definitions or approvals. In both later snapshots, `Resolve("orchardtray.apple")` keeps the saved ID with a null definition. Restore both definitions and the apple approval to recover its label. Discard only the disposable folder when finished. No host or profile changes are needed.

For a future host integration, the operator owns [price approvals and withdrawal](../Configuration/ShopApprovals.md#recover-or-withdraw-approvals). Remove both price keys and confirm a successful refresh before unloading the pack, then refresh again. Stop on a failed refresh because an earlier listing may remain visible. Preserve saved IDs and holdings.

## Red apple operator walkthrough

Use a private, isolated dedicated test scene on this PC with disposable server DATA and a separate test profile. Keep the [Orchard Tray project](OrchardTray/orchardtray_goods.sbproj) and its listed assets together. The host must load the project for the [Red apple](OrchardTray/Assets/orchardtray/products/apple.drngood) definition to be discoverable. Copying files to scratch alone does not mount them.

### Start disabled and verify the inputs

On a fresh host with the three files below absent, expect no shop listings, no food approvals and `Needs are disabled.` in the private reply to `rp needs`. All paths below are relative to the dedicated server's `FileSystem.Data`. Keep these files outside the public pack, client data and map overrides.

| Server path | Private test input |
| --- | --- |
| `darkrp/shop-prices.json` | [Shop example](orchardtray-shop-prices.example.json) lists `orchardtray.apple` at 5 per unit with a holding limit of 8 per account. |
| `darkrp/food-approvals.json` | [Food example](../Configuration/food-approvals.example.json) assigns `orchardtray.apple` 15 fullness points. |
| `darkrp/needs.json` | [Disabled example](../Configuration/needs.example.json) starts with tracking off and a 60-second interval. The separate debit flag defaults to false. |

The two approval examples cover only the apple. Leave `orchardtray.pear` unlisted and without points for this check. Preserve unrelated entries when preparing a combined policy. From the game root in PowerShell 7.4+ on Windows, check the public definition against the private food sample before installation.

```powershell
$config = './Docs/Configuration'
$check = & "$config/Test-NeedsSetup.ps1" -Needs "$config/needs.example.json" -FoodApprovals "$config/food-approvals.example.json" -Project './Docs/Addons/OrchardTray/orchardtray_goods.sbproj'
$check.Enabled
$check.ProductInventory
```

Expect `False` and one `Available` apple definition. This confirms a serialized ID match only. Verify the [shop listing](../Configuration/ShopApprovals.md) separately with `rp_shop 1` after startup or a successful dedicated console `rp_shop_refresh`.

### Enable tracking before debits

1. With the approval files in place, set `darkrp/needs.json` to `{"Enabled":true,"SecondsPerPoint":60}`. Restart the isolated host and join with a ready profile. The first eligible join loads Needs and food together. File edits and shop refreshes do not reload that pair in an existing scene. Expect private fullness status and preview only when eligible. No consumption is authorized.
2. **Stop all writers and back up the entire server DATA root before opting in.** Include profiles, inventories, journals, receipts and configuration from one consistent point. Verify a full restore in isolation and confirm the running and recovery builds support v4 food debits. Leave debits off until this is done.
3. For an explicit debit test, use `{"Enabled":true,"SecondsPerPoint":60,"AllowV4FoodDebits":true}` in `darkrp/needs.json`. Recheck the actual candidate files with [Test-NeedsSetup](../Configuration/NeedsPolicy.md#check-needs-and-food-together). Expect `DebitsEnabled=True` only with both switches true. Restart and rejoin. An invalid first pair leaves Needs off. A rejected reload can retain an earlier pair.

### Verify one apple in the native client

**Pending native evidence.** These are expected results for an isolated host and client run. The offline report cannot confirm UI behavior, saved inventory or recovery. Keep Characters, Economy, Commerce and Inventory enabled for this exercise. Use a ready, living player with enough funds and space for two apples.

1. **Buy and count.** Start with no apples. Request `rp_buy orchardtray.apple`, review the private 5-unit quote in F6 and deliberately confirm with its `rp_buy_confirm <code>` command within 30 seconds. Repeat with a fresh quote for the second apple. Verify a count of 2 in `rp_inventory 1` or the appropriate page. This leaves a second item available to detect an accidental double debit.
2. **Make room for a gain.** Open `rp_help` → Inventory → **Check my needs**. Check F6 or issue `rp needs`. A fresh session starts at 100. Stay alive and active until fullness drops below 100. At the sample interval each point takes 60 active seconds. At full capacity expect no usable offer.
3. **Select and preview.** Use **Choose held item** and select `orchardtray.apple`. Selection fills the ID only. Click **Preview fullness change**. Verify the private count and projected gain, capped at 15 and at the remaining space to 100. At 92 expect a gain of 8. Both steps leave the count at 2. With tracking alone expect preview only. With both switches enabled, expect **Consume one** for the current offer.
4. **Confirm once.** Click **Consume one** once before 30 seconds elapse. Keep the profile, approval and preview gain unchanged during that interval. Verify the private success reply, one remaining apple and one bounded gain. A stale offer or rejected write must grant no gain. If the outcome is uncertain, recheck inventory and reconcile storage before requesting another offer.
5. **Check retry and expiry.** In a controlled QA fixture, redeliver the same confirmation. Expect rejection, still one apple and no second gain. A fresh preview is a different request. Once eligible again, let a new offer expire for at least 30 seconds and verify it cannot debit. Another player should see neither the offer nor the private result.
6. **Reconnect and restart.** Rejoin with the same account, then restart the isolated host with the same disposable DATA and rejoin again. After each, expect one apple, a fresh fullness session starting at 100 and no usable old confirmation. Verify against the same account and record the counts, private results and recovery outcome without saving confirmation codes.

### Roll back safely

To stop further debits, set `AllowV4FoodDebits` to false or omit it in a valid pair. Set `Enabled` to false to stop tracking too. Restore the previous complete approvals, restart and verify status and the absence of a consume offer. Disabling does not reverse committed inventory changes. After a v4 debit, keep a v4-compatible reader or stop all writers and restore the **entire matching pre-upgrade backup**, including legacy-compatible configuration. An older strict reader may reject even a false debit key. Restoration loses subsequent changes. Never truncate journals or mix profiles and receipts from different snapshots. See [backup requirements](../Configuration/NeedsPolicy.md#back-up-before-allowing-version-4-debits).

## Current host listings

On the dedicated game thread, use the active gameplay scene to request public product metadata. The host owns pricing, stock and refresh. Compiled consumers need no operator files, registration lists or hand-built approval IDs.

```csharp
if ( !DarkRPNext.Api.Rp.Server.TryGetApprovedProducts( scene, out var products ) ) return;
var notebook = products.Resolve( "papermill.notebook" );
```

- **True** gives a fresh read-only catalog. An empty `products.Products` list means no current listings matched. Removed, replaced or changed definitions and zero-stock listings are omitted. A missing exact ID has a null `Definition`.
- **False** gives null. Clear the previous view. Check the active dedicated scene, shop startup, Characters, Economy, Commerce and Inventory, then verify the [shop refresh](../Configuration/ShopApprovals.md). Missing initial approvals, rejected refresh or failed discovery can leave this query unavailable even when the ordinary shop retained older listings.

Read again after mount, registration, scene or policy changes. This query does not reload shop policy or authorize a purchase. To explicitly approve nothing, the operator can apply `{}` and confirm a successful `rp_shop_refresh`.

## Check a PaperMill collection

For a private host with Inventory enabled, this example uses the saved IDs from the [notebook](../../Examples/Addons/PaperMill/Assets/papermill/products/notebook.drngood) and [postcard](../../Examples/Addons/PaperMill/Assets/papermill/products/postcard.drngood). Keep `darkrp/collection-goals.json` in the operator’s `FileSystem.Data` outside the public pack. This is a complete one-goal example. Preserve other goals when merging it.

```json
{
  "Enabled": true,
  "Goals": {
    "papermill.travel_kit": {
      "Title": "Travel stationery",
      "FrenchTitle": "Papeterie de voyage",
      "Hint": "Check the shop for notebooks and postcards.",
      "FrenchHint": "Cherchez les carnets et les cartes postales en boutique.",
      "Targets": {
        "papermill.notebook": 1,
        "papermill.postcard": 2
      }
    }
  }
}
```

Compile this client menu helper with the game. Call `AddButtons` once per fresh menu and run each callback only on a player click.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class PaperMillChecklist
{
	public static void AddButtons( Action<string, Action> addButton )
	{
		addButton( "List goals", () => InventoryActions.TryRequestGoals( 1, french: false ) );
		addButton( "Voir les objectifs", () => InventoryActions.TryRequestGoals( 1, french: true ) );
		addButton( "Travel stationery", () => InventoryActions.TryRequestCollection( 1, french: false ) );
		addButton( "Papeterie de voyage", () => InventoryActions.TryRequestCollection( 1, french: true ) );
		addButton( "Missing items", () => InventoryActions.TryRequestMissingItems( 1, french: false ) );
		addButton( "Articles manquants", () => InventoryActions.TryRequestMissingItems( 1, french: true ) );
	}
}
#endif
```

Click **List goals** or **Voir les objectifs** first. Check the private reply for Travel stationery at number 1 before using the fixed buttons above. Recheck after changing the list. For multiple goals, use the [Orchard Tray directory and selector](OrchardTray/README.md#choose-a-collection-goal) to choose the current number across four pages of three goals each. Positions 1–12 follow ordinal goal ID order.

With one notebook and one postcard held, the checklist should show 1/1 and 1/2 with one postcard remaining. A second postcard completes the checklist. Reading it spends nothing, awards nothing and leaves the items in inventory. Saved items may count even when the shop no longer lists them.

Choose **Missing items** or **Articles manquants** separately to see only the shortfall. In the same example, expect one `papermill.postcard` and no notebook row. Once both targets are met, expect a completion message. Neither opening the menu nor reading the full checklist sends this second request.

The operator can provide a short `Hint` for incomplete goals. French uses `FrenchHint` when present and otherwise falls back to `Hint`. The hint suggests where to look. Always check the current shop listing for availability.

## Compiled contributions

For a dedicated shop integration with scene registration, pricing and teardown, follow [Bindery bookmark shop](Bindery.md). The example below builds a standalone catalog for inspection. Choose one registration path per catalog.

Compile `Examples/Addons/Compiled/BinderyProducts.cs` with the game. This standalone demonstration uses synthetic approvals to inspect a bookmark. For live host listings use the query above.

```csharp
using System.Collections.Generic;
using CityExamples;
using DarkRPNext;

var registrations = new List<ProductDefinition>();
BinderyProducts.Register( registrations );

// Simulated host input for this example only.
var approved = new[] { "papermill.notebook", "bindery.bookmark" };
if ( !ProductCatalog.TryDiscover( registrations, approved, out var shop, out var error ) )
    throw new System.InvalidOperationException( error );

var reference = shop.Resolve( "papermill.notebook" );
```

With Paper Mill mounted, `shop.Products` contains the bookmark followed by the notebook. The postcard has no approval. The catalog supplies display metadata only. The server must separately verify the source of mounted packs, the shop, actor and transaction. Product IDs alone do not prove package identity. Keep prices, stock, purchases and entitlements out of the content pack.

## Inspect a saved product ID

Compile [ProductLookup.Server.cs](../../Examples/Addons/Compiled/ProductLookup.Server.cs) alongside its caller in the same trusted server assembly with `SERVER` defined. Call `CityExamples.ProductLookup.DescribeCurrent(scene, savedId)` for a fresh host read. The helper accepts a validated ID and never opens a profile. To compare snapshots offline, use the following example without a mounted pack or price file.

```csharp
const string id = "papermill.notebook";
var items = new[] { new DarkRPNext.ProductDefinition( 1, id, "Pocket notebook", "A stitched notebook." ) };
if ( !DarkRPNext.ProductCatalog.TryBuild( items, new[] { id }, out var listed, out _ )
    || !DarkRPNext.ProductCatalog.TryBuild( items, System.Array.Empty<string>(), out var withdrawn, out _ ) )
    return;

var before = CityExamples.ProductLookup.Describe( listed, id );
var after = CityExamples.ProductLookup.Describe( withdrawn, id );
```

Expect `papermill.notebook — Pocket notebook` followed by `papermill.notebook — unavailable`. A null snapshot returns `Catalog unavailable.` Supply a fresh snapshot and an already validated ID. An unavailable definition alone cannot tell whether approval was withdrawn or a pack was removed. The label grants no purchase rights. See [versioning and removal](Versioning.md).

## Rebuilding and recovering missing items

- `TryDiscover` combines mounted and compiled products. `TryBuild` takes explicit definitions and the same approval list. Both validate all contributions before filtering, including unapproved ones. Invalid input, duplicate definitions or repeated approvals return false with a null candidate. Do not install a failed candidate.
- Success produces an immutable snapshot ordered by ordinal ID. An empty approval list yields no products. An approved ID with a missing definition contributes no listing.
- Keep the original ID in saved data. `Resolve(savedId)` returns that exact ID with a nullable definition. When the definition is absent or unapproved, display it as unavailable. Retain the saved record and resolve the ID again against a fresh snapshot after the pack and approval return. No save or economy writes occur here.

Run `pwsh -NoProfile -File ServerTests/Addons/Check.ps1` from the game root. The runner compiles the example against configured engine assemblies, reads both sample files with strict JSON fields and simulates resource discovery, collisions, removal and restoration. Actual engine asset loading and packaged distribution require separate verification.
