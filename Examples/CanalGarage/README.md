# Canal Garage • optional buggy assignment

The [public model pack](../Addons/CanalGarage/canal_garage.sbproj) lists one model. Keep this operator folder outside the pack. No vehicle or map is included.

## Use your own model

Run [New-GarageDefinition](New-GarageDefinition.ps1) from the repository root in PowerShell 7.4 or later. Supply an existing author-owned content project's Assets directory and a separate existing disposable output folder on a fixed local drive outside the engine and game checkout. Replace the example paths with your own. The model path starts immediately below Assets.

```powershell
& ./Examples/CanalGarage/New-GarageDefinition.ps1 -Workspace 'C:\Scratch\Garage' `
    -AssetsRoot 'C:\MyFleet\Assets' -Model 'vehicles/wharf/van.vmdl' `
    -VehicleId 'wharffleet.van' -DisplayName 'Wharf Van'
```

The wrapper checks for a nonempty local source, rejects linked paths, common placeholder names and the separate game's buggy reference, then calls [New-VehiclePack](../../Docs/Addons/New-VehiclePack.ps1). Keep [Write-LocalPack](../../Docs/Addons/Write-LocalPack.ps1) beside that generator. Expect only `wharffleet_fleet/wharffleet_fleet.sbproj` and `wharffleet_fleet/Assets/wharffleet/fleet/van.drnveh`. An existing destination stops generation.

Keep the stable ID `wharffleet.van` as the price key and assignment `ModelId` in separate private copies of the templates below. The marker still uses the physical bay key. No model is copied or mounted. Verify ownership, rig, compiled dependencies and matching root renderer on the host and clients separately before enabling. Leave the original buggy pack out.

## Check the original buggy dependency before enabling

**Blocked with the current project inputs.** Leave Canal Garage, its price and its startup assignment out of the active set until a provider is available. The [model definition](../Addons/CanalGarage/Assets/canalgarage/fleet/quay_buggy.drnveh) requires `vehicles/buggy/buggy_rigged.vmdl` and its compiled dependencies in the mounted content of the host and each client. Neither [the parent](../../darkrp_next.sbproj) nor this addon declares a provider.

The installed copy lives under the separate `facepunch.sandbox` game. Its model metadata has publishing disabled for `local.buggy_rigged`. Do not add either identifier as a dependency. The first would bring in another game's assemblies, including its own player and vehicle classes. The second is an unpublished local asset configuration. An editor reference alone does not install runtime content.

For a private local check from the repository root, inspect the two sample inputs and the parent asset directory. This read-only check intentionally stops on the current checkout. It checks direct files only. If a content package is supplied separately, verify its mounted paths independently.

```powershell
$pack = 'Examples/Addons/CanalGarage'
$project = Get-Content -Raw -LiteralPath "$pack/canal_garage.sbproj" | ConvertFrom-Json
$model = (Get-Content -Raw -LiteralPath "$pack/Assets/$($project.Resources)" | ConvertFrom-Json).Model
if (-not ((Test-Path -LiteralPath "Assets/$model" -PathType Leaf) -or
          (Test-Path -LiteralPath "Assets/${model}_c" -PathType Leaf))) {
    throw "Missing parent asset $model. Leave Canal Garage disabled until a compatible content provider is verified."
}
```

Use a verified content-only provider for that exact path, or adapt a private sample copy to a locally available, authorized rigged vehicle. In the latter case update the definition's `Model` and use an authored car whose root renderer resolves to that same path. A loose model alone cannot supply the working car.

If the resource loads with a missing or error model, expect `Vehicle listings paused. Missing or invalid vehicle model for canalgarage.quay_buggy.` The host clears the approved catalog before discovery, so other listings can disappear too. To recover, withdraw this sample definition and its private price and assignment together, preserve unrelated entries and check `rp_vehicles_refresh` on the next authorized host. Confirm the previous listings return before diagnosing marker keys. A skipped resource can also leave the price without a matching definition.

## Author the root

The local reference is `addons/sandbox/Assets/vehicles/buggy/buggy.prefab` in the installed game. Its enabled root has a `FourWheelVehicle`, its driver seat and a skinned renderer using `vehicles/buggy/buggy_rigged.vmdl`. The parent project does not supply these assets. Confirm the prefab, its dependencies and the exact model resolve on the intended private host and clients before use. A missing or error model fails discovery.

For an authored instance, keep the car as an independent, empty, host-controlled network root with no owner, automation claim or `Ownable` in its hierarchy. Put exactly one enabled [GarageVehicleMarker](../../Code/Roleplay/Modules/Vehicles/Shared/GarageVehicleMarker.cs) on that root before host initialization.

| Marker field | Example |
| --- | --- |
| MapId | `drn.old-town` |
| VehicleKey | `canalgarage.east_bay` |

The map ID is illustrative. Match the canonical ID of the single loaded launch map in both the marker and the private filename. Keep the key unique even among disabled markers. Do not use a runtime GUID.

## Check the opt-in driver before binding

The marker identifies a bay. A stock driver chair still uses ordinary seating rules. To opt in, replace the driver component with `GarageDriverSeat` on its existing chair object, preserve the authored seating layout and set `FourWheelVehicle.Seat` to that exact component. Keep ordinary passenger seats on separate objects. Adding a second chair or putting the garage chair on a passenger leaves the intended driver unprotected. The dedicated host checks assigned driver access. An unassigned garage chair can allow ordinary entry, and a local prompt alone proves nothing about access.

Choose the driver policy on the authored seat before startup. Leave **OwnerOnly** off for guest-capable driving (the default). Enable it for owner-only driving while assigned. This setting grants no pass and does not remove seated occupants.

For a private author check, include [CheckGarageCar.Server.cs](CheckGarageCar.Server.cs) in the parent game's server compilation alongside its internal ID validators. Keep it outside the public data pack. With the launch map loaded and the empty network car active, call this from an explicit author action before attempting a bind. Supply the intended driver independently of the current Seat reference so a mistaken passenger assignment is detectable.

```csharp
// In a server method returning string, with System.Linq and DarkRPNext in scope.
if ( !VehicleModelCatalog.TryDiscover( out var models, out var error ) ) return error;
var model = models.SingleOrDefault( row => row.Id == "wharffleet.van" );
return DarkRPNext.Examples.CheckGarageCar.FirstIssue( car, intendedDriver, "canalgarage.east_bay", model, ownerOnly: false );
```

Correct the first reported issue in the authored source and repeat on a fresh scene. A null result checks layout only. Host startup capture, model approval, unique approved path, automation claims, availability and quota still require operator review. The sample never changes the scene or attempts a bind.

For owner-only authoring, pass `ownerOnly: true` to check your intended setting. The original four-argument call checks the guest-capable default. Neither call edits the seat.

After startup, optionally include [CheckGarageAssignment.Server.cs](CheckGarageAssignment.Server.cs) in the same private server compilation. Call `GarageBindings.CanalAssignmentIssue(car, intendedDriver)` with the intended `GarageDriverSeat`. This sample partial reads the parent registry directly to distinguish pending startup, missing assignment and replacement of the original driver chair. A null result confirms only the captured seat binding. It reveals no account information and makes no admission decision.

For an explicit owner check in a client menu, call `VehicleActions.TryRequestDriverAccess(id, french)` on click using the selected root's 32 lowercase hexadecimal digits without dashes. The stable bay key and model ID serve different purposes. Wait for the private reply before describing the driver policy.

## Add four client menu buttons

Include [GarageMenu.Client.cs](GarageMenu.Client.cs) in a compiled client menu with the parent API. In a fresh menu panel, pass a page from 1 through `int.MaxValue / 3` and the current language. For example, with `Sandbox.UI` in scope, bind page one like this.

```csharp
var retireButtons = CityExamples.GarageMenu.AddButtons( (label, click) =>
{
    var button = menu.AddChild<Button>();
    button.FocusOnClick = false;
    button.Text = label;
    button.AddEventListener( "onclick", () => click() );
}, 1, french );
```

Opening the personal garage requires an idle overlay and follows the game's current language. **Borrowed vehicles** requests passes you received. **Vehicles I share** requests passes you issued. These shortcuts use the supplied page and current language. Keep the returned action and call `retireButtons()` before removing controls, unloading or rebuilding for a different page, language or spawn. Creating buttons sends nothing.

**Garage capacity** asks privately for active and parked totals and limits across all batches. It leaves the current guest draft, filter and page alone. Use a separate click and wait for the host reply. An unavailable catalog gives no evidence of free space.

In the attached directory, click **Check garage space** for remaining active slots and parking spaces. Only active slots can be unlimited. Beside issued passes, click **Check guest pass allowance** for the remaining session budget, whether grants are enabled and whether session passes are enabled. A positive budget alone does not authorize a grant. Both snapshots clear when the directory is rebuilt, the language changes or the visit ends. Request a fresh snapshot manually.

For an independent full-title field, call `CityExamples.GarageLabelLookup.TryAttach(menu, out var lookup)` after spawn. Keep the instance and call `lookup?.Detach()` when leaving the page. Enter the complete English or French vehicle label and click **Check matches** for private active and parked counts in the current UI language. Typing sends nothing. The check accepts up to 64 input characters and a 32-character title after trimming outer spaces and Unicode normalization. It preserves the original draft. An unavailable response gives no count.

Enter a model name, tag or alias in the separate search field. Use 1–48 characters with single spaces between words. **Search active vehicles** and **Search parked vehicles** request up to three owned vehicle IDs privately in F6. Each has its own page. Editing the phrase resets both pages to one. Typing and paging send nothing. A match leaves the selected vehicle unchanged.

For an ownership summary, enter the exact model ID (for example `canalgarage.quay_buggy`) in **Exact model ID** and click **My vehicles of this model (F6)**. The private reply distinguishes active and parked counts. A count alone guarantees no available slot. This separate field survives paging and leaves your search, vehicle selection and pass drafts unchanged.

For a group, set the passenger minimum from 1 to 8 and choose **Nearest active vehicle** with that minimum. Changing the minimum retires earlier results. A match reserves no seats. Select the ID and use **Check seats by ID** for a fresh read.

With **Owned vehicle ID** empty, choose **Find my nearest active vehicle** or **Find my nearest parked vehicle**. A match shows one eligible vehicle ID. Click the ID to fill the field, then choose **Check seats by ID** or **Open garage with ID** separately. The lookup never moves a vehicle or changes a pass.

To fill an empty **Owned vehicle ID** field, use **Choose by exact model** for active or parked vehicles. Each has its own page. Alternatively, set the passenger minimum and page in the seat finder, then use **Choose active** for free passenger seats or **Choose parked** for design capacity. Both pickers show up to three private IDs. Click one ID to copy it into the empty field. Changing the query, page or language, or editing the draft, retires the choices. Checking seats and opening the garage still take separate clicks. Your borrowed return reference stays independent.

For a partial model name, tag or alias, use **Choose active search result** or **Choose parked search result** with the corresponding search page. For a full English or French vehicle name, use **Choose by full label**. Typing or copying a label resets its own page to one. Each lookup needs a click. Choosing an ID leaves both search fields intact.

**Occupied vehicles of this model** uses the same exact model ID. Click it to request up to three owned vehicle IDs privately in F6. Previous and Next move only this directory’s page. Editing the ID resets it to page one. Occupied vehicles may be absent from selectable rows. The directory reveals no occupant details and selects nothing.

1. Close F6 and enter one returned vehicle ID in **Owned vehicle ID from F6** directly below the directory. Verify any retained ID before using it. Changing the model or page keeps this draft.
2. Leave text focus and click **Check seats by ID** for a fresh occupancy read. Close F6 after checking the result. This step leaves the garage closed and preserves the model search, title and pass drafts.
3. Click **Open garage with ID** only when you want to carry that ID into a fresh garage lookup. The garage still requires an explicit search. Neither step reviews or revokes guest access.

The panel keeps independent pages for **My vehicle titles**, **Guest access locked**, **Active slots by model**, **Parked slots by model**, **Borrowed passes** and **Issued passes**. Previous and Next change only the local page. Click the directory name to request up to three rows privately in F6. The host determines the available pages. Browsing leaves the title draft, selected vehicle and guest settings untouched. After switching languages, use the newly displayed buttons.

Choose **Guest access locked** to page through your named active and parked vehicles with guest access locked. Switching languages preserves the page. Click **Accès invité verrouillé** to request a fresh French result.

To check one full title, enter it and choose **Check locked matches**. This requests a private F6 result for that label among your vehicles with guest access locked. The field keeps its exact spelling and accents. Neither title lookup changes the selected vehicle, directory pages, locks or passes.

For a capacity breakdown, click **Active slots by model** or **Parked slots by model**. The private counts can include unavailable models that still occupy slots. Reading a group never selects, parks or retrieves a car. Custom menus can call `VehicleActions.TryRequestActiveGarageUsage(page, french)` or `VehicleActions.TryRequestParkedGarageUsage(page, french)` on demand. A true return means the page passed local validation.

Click **Guest pass terms** beside issued passes to request the current duration rules and remaining grant budget in F6. This keeps your selection, page and pending review intact. The reply reserves no pass and does not establish access.

Even without a selected row, enter the vehicle root ID in **Owned vehicle ID from F6** below the occupied directory and choose **Check issued pass by ID**. Use 32 lowercase hexadecimal digits from the owner directory. This requests private status in F6 and leaves the garage closed. The owner ID and borrower return reference stay separate across page, selection and language changes. Detaching the panel discards both drafts.

For a group, set the minimum with **One fewer passenger** or **One more passenger**. Choose 1–8 passengers in addition to the driver. Changing the minimum resets both seat searches to page one. Each keeps its own page. Previous and Next move locally.

Click **Find vehicles** for active owned vehicles with an empty driver seat and enough free passenger chairs. Click **Parked vehicles** separately for the passenger capacity recorded for parked vehicles. This design capacity tells you how many passenger seats the vehicle was built with. It gives no assurance of current vacancies or retrieval readiness. Both searches use private F6 replies and leave vehicle selection, reservations and retrieval untouched.

Use **Check seats by ID** with the exact owner vehicle ID or **Check selected vehicle seats** for a row bound with `BindActiveVehicle`. The private F6 reply distinguishes driver occupancy from free and total passenger chairs on the active vehicle. It identifies no occupants and promises no entry. The read leaves both pass drafts and your selection alone.

With an active or parked owner row bound, choose **Check selected vehicle’s issued pass** for that vehicle’s current lock and remaining time or session duration. The sample passes the selected vehicle’s root ID to `VehicleActions.TryRequestIssuedPass`. It leaves the borrower’s return field untouched. Check F6 for availability. Neither read changes guest access.

The host shows active or parked status for owned titles. Both pass lists show remaining time for timed passes, rounding partial minutes up. Only the borrower sees the private return reference. Click again for updated information.

Choose **Next issued pass to expire (F6)** to check the earliest timed pass you issued this session. The private reply includes a vehicle ID only when the host can verify the owner row. It omits guest identities and return references. The read leaves your selection, page and drafts unchanged.

Choose **Next borrowed pass to expire (F6)** for the earliest current timed pass, its remaining time and its return reference. Session passes have no deadline and are omitted. The read leaves the page and return draft untouched. Check the reference again before preparing a return.

Choose **Find nearest borrowed pass**, then **Inspect this pass (F6)** to check its current status privately. These steps leave both draft fields unchanged and never return a pass.

For one borrowed pass, leave the return field empty and click **Choose a return reference** on the desired borrowed page. Click one private reference to fill only that field. Changing the page, editing the field or switching languages retires the choices. The vehicle ID stays separate.

You can also close F6 and type the return reference using all 32 lowercase hexadecimal digits. Leave text focus and choose **Check this borrowed pass** for a private F6 status. The read keeps the reference and page intact and leaves the garage closed.

To prepare a return, close F6 and choose **Open single-pass return draft** separately. The native garage must be idle. Check the reference there, then choose **Review return one** and confirm separately if you intend to return it. Opening the draft never returns a pass or starts **Return all**.

### Inspect one selected vehicle

After attaching the lookup, call `lookup.BindSelectedVehicle(selectedRow.Id, selectedRow.ModelId)` from your menu’s selection handler. Take the lowercase 32-digit hexadecimal vehicle instance ID and canonical model ID from the same current private owner row. Never infer the model from the editable label. If you only have the instance ID, use `lookup.BindSelectedVehicle(selectedRow.Id)` for the individual title read.

Bind again whenever the row is replaced, even if the IDs match. Call `lookup.BindSelectedVehicle(null)` when the selection clears or its source retires. The native garage keeps its selection private, so your menu owns these notifications.

To offer a short driver pass, use `lookup.BindActiveVehicle(selectedRow.Id, selectedRow.ModelId)` only for a current active owner row. Use the ordinary binding for parked or unknown rows. Compile this example with the parent client so the existing private overlay checks are available.

Type the intended guest’s 17-digit SteamID64 or leave the field empty and click **Choose online guest**. Browse four players per page. The account suffix expands beyond five digits when needed to distinguish guests across pages. Choosing a guest fills only the draft. The picker leaves typed text intact. A roster change, including a reconnect, retires a picked identity and any pending confirmation. Choose again after rebuilding the directory.

Leave text focus and choose **Review 2-minute pass**. Verify both the vehicle and guest. Cancel keeps the guest draft. Editing the account, changing page, switching language or rebinding retires the confirmation. Only **Confirm up to 2 minutes** requests a pass, which can replace the current guest. It never retries as a ten-minute or session pass. The host decides eligibility and duration. Use **Check selected vehicle’s issued pass** separately to check current status. A status read alone cannot identify the guest or prove this request succeeded.

**Selected model • active titles** and **Selected model • parked titles** each have their own page. Previous and Next move locally. Click the directory name to request up to three owned titles for that model and state in F6.

If several vehicles share a model, click **Selected model • active IDs** or **Selected model • parked IDs**. Each list has its own page and includes untitled vehicles. Without a selected row, the standalone `GarageMenu.AddButtons` sample offers **Active buggy IDs** and **Parked buggy IDs** for `canalgarage.quay_buggy`.

For these lists, use the same **Owned vehicle ID from F6** field below the occupied directory. Verify the ID before clicking **Open garage with ID**, especially if you have since selected another vehicle.

The native garage opens with a draft only. Click **Find exact vehicle ID** there, verify the returned row and select it yourself. An already open garage keeps its draft. The addon never submits a lookup, changes the selection or intercepts the native reply. For ordinary browsing choose **Open garage**, or **Open my garage** in the standalone menu.

Rebinding resets all four selected-model pages to one and retires the earlier buttons. It leaves the other directories and the label draft untouched.

Click **Read selected vehicle title** for the localized name. The host checks ownership and may return an empty title or skip a throttled request. Only one read can be pending in the panel. **Cancel title request** stops listening locally. Changing selection, changing language or detaching also discards the result. Nothing retries automatically.

**Copy to label search** is a separate click. Any edit after requesting the title disables copying, even if you restore the original spelling. Copying leaves the vehicle selected and sends nothing. Use **Check matches** separately.

## Private operator review

1. With Vehicles enabled and quota available, merge the [sample price](vehicle-prices.example.json) into the private `darkrp/vehicle-prices.json` only after reviewing the model. The path must have exactly one catalog ID and a positive approved price.
2. The [assignment template](garage-assignments/drn.old-town.example.json) uses that ID and marker key. Its account placeholder deliberately fails validation. In a private copy only, replace it with the authorized individual SteamID64 as a 17-digit string. For the example map the server DATA path is `darkrp/garage-assignments/drn.old-town.json`. Preserve other assignments.
3. For later authorized host checks, `rp_garage_preview` checks the batch without assigning. An invalid entry blocks the batch. Verify the key with `rp_garage_list 1` after a fresh scene startup. Physical driving and seat access require separate checks.
4. To retire the example, remove the private assignment before the next startup and withdraw its price and model together. See [operator guidance](../../Docs/Configuration/VehiclePrices.md) for live unbinding and refresh behavior.
