# Map vendor displays

Mount [PaperMill](Products.md) and the separate [PaperMillVendor addon](../../Examples/Addons/PaperMillVendor/papermill_vendor.sbproj). The host must approve both products through its [shop policy](../Configuration/shop-prices.example.json). The [stall resource](../../Examples/Addons/PaperMillVendor/Assets/papermillvendor/stalls/canal.drnvend) lists the postcard first and the notebook second.

A shared `.drnvend` asset contains three public fields for native resource loading.

| Field | Rule |
| --- | --- |
| `VendorId` | Unique across mounted vendors. Use `pack.item` with each part matching `[a-z][a-z0-9_]{0,31}`. |
| `DisplayName` | 1–64 UTF-16 units in NFC. Use single interior spaces. Omit angle brackets, controls, formatting characters and invalid Unicode. |
| `ProductIds` | 1–16 distinct canonical IDs in display order. Each must resolve exactly in the current approved product catalog. Different vendors may share products. |

## Selling in the city: store counters, not markers

A vendor resource only describes what a stall offers. Players buy at a real store: a `DrnStoreSite` counter with an NPC clerk, or staff on duty (Stores module, [README](../../Code/Roleplay/Modules/Stores/README.md)). DarkRP Next has no hidden or floating world markers. A new pack should not place a **Vendor Marker**.

- **Server owners:** add a site to `darkrp/stores/<map>.json`, or use `rp_store_add` in game. Put the vendor's `ProductIds` in the site's `products` and pick a kind: General, unless the stall sells weapons or armour. Only approved Shop products are sold; any other id is skipped.
- **Compiled addons:** a runtime registration (`RegisterSite` / `UnregisterSite`, host only, never saved, and gone on map change) is coming from Stores, with an `Rp.Stores` wrapper in the [API index](../Architecture.md). A site with the same id in the map file always wins.

## Start with a product and kiosk

Use [New-VendorStarter.ps1](New-VendorStarter.ps1) from the game checkout root on Windows. Generation needs PowerShell 7.4+, and the complete exercise below needs 7.6+ for [dependency ordering](PackDependencies.md#check-a-local-manifest-offline). Keep [New-ProductPack.ps1](New-ProductPack.ps1), [New-VendorPack.ps1](New-VendorPack.ps1) and [Write-LocalPack.ps1](Write-LocalPack.ps1) beside the starter.

Choose your own unused maker prefix, beginning with a lowercase letter and containing up to 25 lowercase letters, digits or underscores. Each maker needs a distinct prefix to avoid collisions. The script cannot check global uniqueness. Use a new destination under an existing private folder on a fixed local drive, outside checkout, installation and mount paths. Check that your temporary directory meets these conditions first. Use letters, digits, hyphens or underscores for the new folder name.

```powershell
$maker = 'birchlanding'
$destination = Join-Path ([IO.Path]::GetTempPath()) ("starter-" + [guid]::NewGuid().ToString('N'))
$starter = & ./Docs/Addons/New-VendorStarter.ps1 -Destination $destination -MakerId $maker
$projects = @(
    "$starter/${maker}_vendor/${maker}_vendor.sbproj"
    "$starter/${maker}_goods/${maker}_goods.sbproj"
)
& ./Docs/Addons/Test-PackSet.ps1 -Manifest "$starter/dependencies.json" -Project $projects
& ./Docs/Addons/Get-VendorReferenceReport.ps1 -Project $projects
```

With the example prefix, expect `birchlanding.journal` before `birchlanding.kiosk` even though the kiosk project was supplied first. The [reference report](Get-VendorReferenceReport.ps1) should show `Matched` at position 1. Each project has one manifest and one public asset. The fifth file, `dependencies.json`, stays beside the two projects. It records local rehearsal order only. Keep prices and approvals separate.

Repeat just the assignment to `$starter` with the same `$destination` to check overwrite refusal. Choose a new destination for revisions. Use the individual generators below for custom labels and multiple products.

## Generate a vendor companion offline

Run the [Purple plum generator example](Products.md#generate-one-inventory-item-offline) once in a fresh private workspace. Stay in the same PowerShell 7.4+ session at the game root. Keep [New-VendorPack.ps1](New-VendorPack.ps1) beside [Write-LocalPack.ps1](Write-LocalPack.ps1). Add a second product and a separate stall project.

```powershell
$second = & ./Docs/Addons/New-ProductPack.ps1 -Workspace $workspace -ProductId 'brookfarm.pear' -DisplayName 'Green pear' -Description 'A pear in a paper sleeve.'
$vendor = @{
    Workspace = $workspace
    VendorId = 'riverbasket.quay'
    DisplayName = 'Quay Fruit Stand'
    ProductIds = @($product.ProductId, 'brookfarm.pear')
}
$stall = & ./Docs/Addons/New-VendorPack.ps1 @vendor
$vendorProject = Join-Path $stall 'riverbasket_vendor.sbproj'
$display = Get-Content -LiteralPath "$stall/Assets/riverbasket_vendor/stalls/vendor_quay.drnvend" -Raw | ConvertFrom-Json
$display.ProductIds
& ./Docs/Addons/Get-PackInventory.ps1 -Project @("$folder/riverbasket_goods.sbproj", "$second/brookfarm_goods.sbproj", $vendorProject)
```

Expect `riverbasket.plum` first and `brookfarm.pear` second. The new vendor folder contains only its project and one display asset. Inventory lists two products and one vendor. It checks IDs only. The generator preserves array order and cannot establish that a host has approved either product. Keep prices and policies outside the pack.

Try these two calls individually. The first should reject the repeated ID before creating a folder. The second should refuse to overwrite the existing project.

```powershell
$duplicate = $vendor.Clone()
$duplicate.VendorId = 'other.quay'
$duplicate.ProductIds = @($product.ProductId, $product.ProductId)
& ./Docs/Addons/New-VendorPack.ps1 @duplicate
& ./Docs/Addons/New-VendorPack.ps1 @vendor
```

Use a fresh workspace for a revised display. The folder name follows the vendor prefix, so changing only the part after the dot still targets the same folder.

## Rehearse a product replacement

Continue from the successful stall generation in PowerShell 7.6+ on Windows. Use [the dependency rehearsal](PackDependencies.md#rehearse-an-explicit-project-set) with project identities from `Org.Ident`. Keep this file outside all three projects.

```powershell
$batch = Join-Path $workspace 'fruit.json'
@'
[
  {"SchemaVersion":1,"PackId":"local.riverbasket_vendor","Dependencies":["local.riverbasket_goods","local.brookfarm_goods"]},
  {"SchemaVersion":1,"PackId":"local.riverbasket_goods","Dependencies":[]},
  {"SchemaVersion":1,"PackId":"local.brookfarm_goods","Dependencies":[]}
]
'@ | Out-File -LiteralPath $batch -Encoding utf8NoBOM -NoClobber
$rehearse = './Docs/Addons/Test-PackSet.ps1'
$plum = Join-Path $folder 'riverbasket_goods.sbproj'
$pear = Join-Path $second 'brookfarm_goods.sbproj'
$projects = @($vendorProject, $plum, $pear)
$rows = & $rehearse -Manifest $batch -Project $projects
$rows | Select-Object PackId, ResourceType, ContentId
```

Expect Brookfarm, Riverbasket goods, then the vendor. This is dependency order. The stall still displays the plum first. Omitting `$pear` entirely produces a missing project error. Now replace the pear with an apple in a new copy of the same provider project.

```powershell
$revision = Join-Path $workspace 'fruit-revision'
New-Item -ItemType Directory -Path $revision -ErrorAction Stop | Out-Null
$newFarm = & ./Docs/Addons/New-ProductPack.ps1 -Workspace $revision -ProductId 'brookfarm.apple' -DisplayName 'Red apple' -Description 'An apple in a paper sleeve.'
$apple = Join-Path $newFarm 'brookfarm_goods.sbproj'
$replacement = @($vendorProject, $plum, $apple)
$diff = & ./Docs/Addons/Compare-PackInventory.ps1 -BeforeManifest $batch -Before $projects -AfterManifest $batch -After $replacement
$diff.Resources | Select-Object ContentId, Change
$references = './Docs/Addons/Get-VendorReferenceReport.ps1'
& $references -Project $replacement
```

The [comparison](PackDependencies.md#compare-complete-sets) reports the pear removed and the apple added. All package dependencies still resolve. The [vendor reference report](Get-VendorReferenceReport.ps1) shows `Matched` for the plum at position 1 and `Missing` for `brookfarm.pear` at position 2. For a label edit alone, preserve the product ID. For this intentional substitution, rebuild the companion beside the revised provider.

```powershell
$updated = $vendor.Clone()
$updated.Workspace = $revision
$updated.ProductIds = @('riverbasket.plum', 'brookfarm.apple')
$newStall = & ./Docs/Addons/New-VendorPack.ps1 @updated
$fixed = @("$newStall/riverbasket_vendor.sbproj", $plum, $apple)
& $rehearse -Manifest $batch -Project $fixed
& $references -Project $fixed
& $references -Project $projects
```

Expect two matches for each report. The revised stall lists plum then apple. Selecting the original projects restores plum then pear.

For standalone use, pass each project once to the report in PowerShell 7.4+ on Windows. It follows each stall's display order. Multiple product definitions for the same referenced ID produce `Ambiguous`. Check `DefinitionProjects` for repeated inputs or conflicting providers. A missing file, duplicate vendor ID or invalid or repeated product reference stops the entire report before any rows appear. With no supplied vendors there are no rows. The report checks ID relationships only. The host must still validate the content and approve each listed product.

## PaperMill host review

For a compiled client menu, use [PaperMillShop](../../Examples/Addons/Compiled/PaperMillShop.Client.cs) with [ShopActions](../../Code/Roleplay/Api/ShopActions.cs). Create one instance per visit and bind `AddButtons` once. **PaperMill stall** requests page one of `papermillvendor.canal`. **All shop items** clears the vendor filter and requests shop page one. **Previous** and **Next** follow the last requested list. They do nothing before the first choice or beyond the local page limits.

Include [ShopActions.Directory.cs](../../Code/Roleplay/Api/ShopActions.Directory.cs). Click **Vendor directory** to request the first page in the current language. Use **Next vendors** or **Previous vendors** for other pages. Look for **Canal Stationery Stall** with ID `papermillvendor.canal` and two products. Click **PaperMill stall** separately to request that exact vendor. Directory reads leave the product list and drafts alone. If the stall disappears between clicks, check the host reply and refresh the directory.

Include [ShopActions.Sellers.cs](../../Code/Roleplay/Api/ShopActions.Sellers.cs). Click **Find notebook sellers** to request page one for the exact [notebook ID](../../Examples/Addons/PaperMill/Assets/papermill/products/notebook.drngood) `papermill.notebook`. Check the private reply for `papermillvendor.canal` before clicking **PaperMill stall**. Use the ID even if the displayed name changes with language. The lookup leaves the directory page and product filters alone. Neither click requests a quote.

For a shop-wide price filter, bind an integer field to `MaximumDraft` and the language choice to `French`. Set the maximum unit price to 25 and click **Apply price limit** for page one of listings costing at most 25 each. Editing the draft sends nothing. **Next** uses the last applied maximum until you apply another positive value. **All shop items** clears the active limit and requests unfiltered page one. **PaperMill stall** switches to the exact vendor without the price filter. Both retain the draft for reuse.

Include [ShopActions.Search.cs](../../Code/Roleplay/Api/ShopActions.Search.cs) with the client example. **Find market goods** searches the shared `market` tag. With the [city market labels](../Configuration/inventory-labels.city-market.json) and [prices](../Configuration/shop-prices.city-market.json), the approved apple, notebook and postcard share that tag. **Find postcard by ID** searches for the full `papermill.postcard` string. Search matches fragments, so check the exact ID in the private reply.

Include [combined shop search](../../Code/Roleplay/Api/ShopActions.SearchBudget.cs). Set `SearchDraft` to `market` and `MaximumDraft` to 5, then click **Search shop within budget**. With the city market labels and prices above, the apple and postcard meet the ceiling and the notebook exceeds it. Shop searches require a positive ceiling. An empty or invalid term never falls back to a price-only request.

Each search starts at page one and leaves the vendor view. **Search shop** uses only the term. **Next** and **Previous** reuse the last locally valid term and optional ceiling in the current language, even after draft edits. **All shop items** clears the active filters. These controls only browse listings.

Include [ShopActions.Featured.cs](../../Code/Roleplay/Api/ShopActions.Featured.cs). The sample shelf is disabled by default and requires separately approved listings. Bind your search field to `SearchDraft` and click **Search shop** to submit a [literal phrase](../../Code/Roleplay/Api/InventorySearch.cs). Both shop search modes accept 1–48 UTF-16 code units with a single ordinary space between words. **Find Pocket notebook** requests the English name directly and leaves the draft untouched. To check the [optional city market shelf](../Configuration/shop-shelf.city-market.json), click **Featured 1** through **Featured 4** separately. Each button requests one page in the current language without submitting your draft or requesting a quote. **Previous** and **Next** still follow your original list. For example, search for `market`, type `papier` without submitting it and click **Featured 1**. The draft stays `papier` and your active search stays `market`.

Wait for each private reply before paging. The sample stall has only two products, so page two can be unavailable. The menu tracks the requested page, even when empty. Neither opening the menu nor browsing requests a purchase quote.

For the built-in [shop browser](../Configuration/ShopApprovals.md), run `rp_vendor papermillvendor.canal 1` after successful shop refresh. For a nearby marked stall, look at it and use `rp_vendor_near`. Both reads are independent of the compiled examples below.

## Compiled PaperMill browser

1. **Build.** Compile [PaperMillBrowser.Server.cs](../../Examples/Addons/Compiled/PaperMillBrowser.Server.cs) alongside its trusted caller in the same dedicated host assembly with `SERVER` defined and the DarkRPNext SDK available. Keep the server suffix. The source stays outside both content packs. It has no startup hook or UI.
2. **Prepare the host.** Verify the sources of both mounted packs. Include `papermill.postcard` and `papermill.notebook` in the complete server price file at `FileSystem.Data` path `darkrp/shop-prices.json`. Run `rp_shop_refresh` in the dedicated host console with an active gameplay scene and [confirm success](../Configuration/README.md#apply-or-roll-back-a-change). A rejected refresh can leave earlier shop listings active.
3. **Read.** Pass the active scene. The browser requests [current host listings](Products.md#current-host-listings) without reading operator files. Replace the entire plain-text listing with the result on every read.

```csharp
var listing = CityExamples.PaperMillBrowser.RenderCurrent( scene );
```

With both sample products approved, the result follows the stall's order.

```text
Canal Stationery Stall
Canal postcard (papermill.postcard)
Pocket notebook (papermill.notebook)
```

**Refresh and teardown.** Clear the listing immediately on approval, registration, scene or mount changes. After a rejected refresh, keep it empty until a successful retry. Removing the vendor or withdrawing either product produces an empty string on the next fresh read. On shutdown, drop the text and catalog. The browser retains no state or subscriptions. To remove the example, remove the call and rebuild without the file. Unmounting the stall alone leaves the products available through the shop.

## Server integration

In compiled server code, import `DarkRPNext`. Request current approvals before resolving the exact vendor ID. A failed read or successful empty catalog leaves the stall unavailable.

```csharp
if ( !DarkRPNext.Api.Rp.Server.TryGetApprovedProducts( scene, out var products )
    || !VendorCatalog.TryGet( products, "papermillvendor.canal", out var vendor ) ) return;
var label = vendor.DisplayName;
var productIds = vendor.ProductIds;
```

`TryGet` scans current vendor mounts on each call. It compares IDs ordinally without trimming or changing case. A missing vendor, duplicate ID, invalid row anywhere in the batch or unavailable product returns `false` and resets `vendor` to `default`. Read the detached row only on success.

Clear the displayed row before refreshing. With a catalog from `Rp.Server.TryGetApprovedProducts`, successful vendor discovery includes a second product scan to compare all approved definitions and their approval identities. A mismatch clears the result. Rebuild products first after changes to mounts, registrations or approvals. A standalone product catalog built from explicit inputs carries no host approval check. Its caller owns freshness.

For multiple stalls, call `VendorCatalog.TryDiscover(products, out var vendors, out var error)` once per refresh. `VendorCatalog.TryBuild(resources, products, out vendors, out error)` accepts an explicit resource sequence. Both return detached read-only rows in ordinal ID order. Zero mounted vendors is a successful empty list. Invalid batches return an empty list and a diagnostic.

The host chooses which map displays these rows and where. This SDK adds no automatic placement, UI or refresh hook. A listing grants no purchase rights. The host alone checks eligibility, price, stock, balance and inventory limits at purchase time and commits payment, inventory changes and receipts. Removing a stall leaves shop policy and saved holdings intact.
