# Municipal fleet models

Copy [Millhaven](../../Examples/Addons/Millhaven) into a separate addon project. Choose your own organization, package ID and asset folder. Set `Metadata.ParentPackage` to the target game ID and list each fleet file relative to `Assets` on its own line in `Resources`.

The [Market Cleanup Cart](../../Examples/Addons/Millhaven/Assets/millhaven/fleet/market_cart.drnveh) references the trolley in installed s&box content. The [Canal Survey Pod](../../Examples/Addons/Millhaven/Assets/millhaven/fleet/survey_pod.drnveh) uses the parent game's hoverball model. The pack contains metadata only. Neither model adds controls, seats, prices, ownership or spawn permissions. A vehicle with an optional `Prefab` can become a car players own (below).

```json
{
  "VehicleId": "millhaven.market_cart",
  "DisplayName": "Market Cleanup Cart",
  "Model": "models/sbox/shop/trolley/trolley.vmdl"
}
```

- Use a stable ID with two parts matching `[a-z][a-z0-9_]{0,31}` separated by one dot. Distinct IDs may share a model.
- Give each vehicle a plain NFC label of 1–48 UTF-16 units. Use single spaces between words. Avoid outer whitespace, angle brackets, control and format characters.
- Pick a mounted model asset. The `Model` field is a typed `Sandbox.Model` reference serialized as a relative `.vmdl` path. Verify dependencies on both host and client.
- Optional: set `Prefab` to the relative `.prefab` path of a drivable car (for example `"Prefab": "prefabs/millhaven/market_cart.prefab"`). With a prefab, the vehicle becomes a car players can own under its `VehicleId` and the garage spawns that prefab (the built-in `drn.buggy` wins an id clash; a missing or broken prefab makes Take out answer unavailable). Without one the vehicle stays metadata only. The path must not be rooted or contain `..`, `\` or `:`, and a bad path rejects the whole vehicle catalogue just like a bad model. The prefab ships in your pack; check it on both host and client.

## Generate a private metadata pack offline

Run [New-VehiclePack.ps1](New-VehiclePack.ps1) from the game root in PowerShell 7.4+ on Windows. Use an existing, exclusive disposable folder on a fixed local drive. The example creates a fresh workspace under your temporary directory. First check that this path is private, unlinked and outside the game, installation and mount folders on this PC.

```powershell
$ErrorActionPreference = 'Stop'
$workspace = Join-Path ([IO.Path]::GetTempPath()) ("fleet-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace | Out-Null
$fields = @{
    Workspace = $workspace
    VehicleId = 'westbank.book_cart'
    DisplayName = 'Library Cart'
    Model = 'models/sbox/shop/trolley/trolley.vmdl'
}
$folder = & ./Docs/Addons/New-VehiclePack.ps1 @fields
$manifest = Get-Content -LiteralPath "$folder/westbank_fleet.sbproj" -Raw | ConvertFrom-Json
if ($manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $manifest.Resources -cne 'westbank/fleet/book_cart.drnveh') { throw 'Check the manifest' }
$asset = Join-Path "$folder/Assets" $manifest.Resources
$vehicle = Get-Content -LiteralPath $asset -Raw | ConvertFrom-Json
if ($vehicle.VehicleId -cne $fields.VehicleId -or $vehicle.DisplayName -cne $fields.DisplayName -or
    $vehicle.Model -cne $fields.Model) { throw 'Check the vehicle metadata' }
$vehicle
```

Expect exactly two files under `westbank_fleet`. The `local.westbank_fleet` manifest references one asset with the three fields above. Library Cart shares Millhaven's trolley path and has its own ID. The generator checks relative path syntax only. It never copies or loads the model. Offline success cannot establish model availability.

The first ID part determines the output folder. A second run with the same prefix refuses the existing destination. Use a new workspace for a revision. The helper prefixes Windows device names in generated asset paths with an underscore while retaining the vehicle ID. Discard only the disposable copy when finished. The live checks below remain separate and deferred.

## Browse Millhaven listings in English or French

Compile [MillhavenListings.Client.cs](../../Examples/Addons/Compiled/MillhavenListings.Client.cs) with the parent client API. Bind a nullable integer field to `MaximumPrice` and the language picker to `French`. Create one instance per visit and call `AddButtons` once. **Read listings** requests the first page with the current price setting.

With the [sample prices](../Configuration/vehicle-prices.example.json) and [labels](../Configuration/vehicle-labels.example.json), enter 12500 and click **Read listings**. Check for `millhaven.market_cart`. Switch to French and click again for **Chariot de nettoyage du marché**. The exact ID and price stay the same.

Enter 0 and click **Read listings** to ask only for vehicles explicitly priced at zero. Neither the cart nor the unpriced survey pod qualifies. **Clear price limit** sets the field to null without sending a request. Click **Read listings** again for the unfiltered page. Browsing grants no ownership and spawns nothing.

Include [vehicle search](../../Code/Roleplay/Api/VehicleActions.Search.cs). Bind the search field to `Term` and send edits to `EditTerm`. Try `cart` in English or `marché` with the French label loaded. Click **Find vehicles** for page one, then use **Next matches** and **Previous matches** only when the reply indicates another page. **Find Market Cleanup Cart** requests the full English name on page one without editing the draft. Both search modes accept a [literal phrase](../../Code/Roleplay/Api/InventorySearch.cs) of 1–48 UTF-16 code units with a single ordinary space between words, and pages 1–9999.

Include [combined search](../../Code/Roleplay/Api/VehicleActions.SearchBudget.cs). Enter `cart` and 12500, then click **Find vehicles within budget**. The ceiling is inclusive. Zero is valid and an empty budget sends nothing. **Find vehicles** starts a term-only search instead.

Editing or clearing either draft sends nothing. **Previous matches** and **Next matches** keep the last locally valid search term and ceiling, using the current language. To use edited filters, click the relevant search button again. **Read listings** uses the current price field independently of the search cursor.

## Discovery and verification

1. After mounting, call `DarkRPNext.VehicleModelCatalog.TryDiscover(out var vehicles, out var error)` on the dedicated host and a clean client. For an explicit resource sequence use `TryBuild(resources, out var vehicles, out var error)`. Expect read-only entries in ordinal ID order, first `millhaven.market_cart` then `millhaven.survey_pod`. Compare each `Id`, `DisplayName` and `ModelPath` with the source files.
2. In a disposable copy, change one model to a nonexistent path. A delivered resource with a null, invalid, error or pathless model rejects the whole candidate with false, an error and zero entries. If the engine skips the resource entirely, discovery cannot detect the omission. Compare with the expected ID list even on success. Restore the asset and retry.
3. Put the same ID in a second pack under a different asset path. Expect failure and no partial results in either mount order. Using the same file path can hide a collision before discovery. Remove the duplicate and rediscover.
4. Unmount Millhaven and rediscover. Its IDs must disappear. An empty mount set succeeds with an empty list. Discard stale selections and cached previews. The snapshot copies strings and cannot guarantee that a model remains available. Treat missing IDs as unavailable and recheck after remount.

Never use a client path or catalog membership as authorization. Any future spawn flow needs independent server policy and fresh model validation.
