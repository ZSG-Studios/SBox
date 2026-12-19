# Updating and retiring addon content

Keep IDs stable when changing labels, artwork or asset paths. Use a new ID for a different entitlement. Never reuse a retired ID for unrelated content. An ID identifies a record across releases and cannot establish who supplied the pack.

Job and product resources currently require `SchemaVersion` 1. A pack release number belongs outside that field. Property groups use the [four documented fields](PropertyGroups.md#author-the-pack). Test a replacement with the previous files removed from discovery. Mounting both versions with the same IDs rejects the candidate.

## Compare two private inventories

Keep [Compare-PackInventory.ps1](Compare-PackInventory.ps1) beside [Get-PackInventory.ps1](Get-PackInventory.ps1). From the game root in PowerShell 7.4+ on Windows, run the [Elmbridge job and companion steps](Elmbridge.md#generate-the-two-projects) through step 2 only. Use the same session and stable private copies on this PC. Generate a revision with only the job label changed.

```powershell
$comparePacks = './Docs/Addons/Compare-PackInventory.ps1'
$originalJob = Join-Path $folder 'elmbridge_jobs.sbproj'
$agendaProject = Join-Path $companion 'elmbridgeagenda_briefs.sbproj'
$revisionRoot = Join-Path $workspace 'label-revision'
New-Item -ItemType Directory -Path $revisionRoot -ErrorAction Stop | Out-Null
$revision = & ./Docs/Addons/New-JobPack.ps1 -Workspace $revisionRoot -JobId 'elmbridge.archivist' -DisplayName 'City Archivist'
$revisedJob = Join-Path $revision 'elmbridge_jobs.sbproj'
& $comparePacks -Before @($originalJob, $agendaProject) -After @($revisedJob, $agendaProject)
```

Expect `Changed` for the job and `Unchanged` for the agenda. Both use `elmbridge.archivist`. The key is the exact resource type plus content ID. An ID change appears as `Removed` and `Added`. Use `@()` for an intentionally empty side. A missing listed asset or repeated identity within either set stops the report before any rows appear.

| Same identity in both sets | Change |
| --- | --- |
| Same path and bytes | Unchanged |
| Different path, identical bytes | Moved |
| Same path, different bytes | Changed |
| Different path and bytes | MovedAndChanged |

Paths are relative to each project's `Assets` folder. Moving the entire project leaves those paths unchanged. For a path-only revision, preserve the resource bytes and update the manifest's `Resources` entry to its new path. `ContentChanged` compares SHA-256 of the resource bytes, so whitespace or encoding edits also count. Both change flags are blank on additions and removals.

Run the [conflict check](Elmbridge.md#check-for-resource-conflicts) separately on each side for shared paths. This comparison reads explicit local files only. It cannot establish who supplied them, whether they are installed, or whether a host accepted them.

To include provider changes and resolved dependency positions, [compare complete sets](PackDependencies.md#compare-complete-sets) with both dependency manifests. That mode checks conflicts on both sides automatically.

## What survives removal

| Content | Identity and missing-content behavior | Recovery |
| --- | --- | --- |
| [Optional job](JobAdmission.md) | `harbor.dock_clerk` is a session assignment. If the host no longer approves it, the current-job query can fail until reconciliation clears the assignment and returns the player to Citizen. | Restore the definition and approval, refresh and apply again through normal admission. A previous session reserves no seat. |
| [Inventory product](Products.md) | `catalog.Resolve("papermill.notebook")` returns a `ProductReference` with the original `SavedId`. If the approved snapshot lacks that exact ID, `Definition` is null. The private `rp_inventory` view still lists the saved ID and count. | Restore the trusted definition and approval, rebuild the catalog and resolve the same ID. Keep the original receipts and quantities intact. |
| [Property group](PropertyGroups.md) | A title uses canonical map ID and group ID. `catalog.Resolve("drn.old-town", "clocklane.loft", "loft_stair")` preserves the three inputs. A missing group, different map or moved door yields a null `Definition`. Omit the optional door key to check just the group. | Restore the original group and map. For a door reference restore its exact membership too. The title journal is independent of the door instance and display title. |

## Current IDs and historical records

Current job, product and group IDs use [two lowercase parts](README.md#canonical-addon-ids). Each part matches `[a-z][a-z0-9_]{0,31}`. For example, `a1.b_2` passes. `A.b`, `a.2b`, `a.b-c` and a 33-character part fail. Do not trim, case-fold or guess aliases.

The [profile journal](../../Code/Roleplay/Core/Server/Accounts/ProfileJournal.Server.cs) requires **no product ID** in version 1. Version 2 purchase rows use [Purchase.ValidProduct](../../Code/Roleplay/Core/Server/Accounts/Purchase.Server.cs). The [title key](../../Code/Roleplay/Modules/Property/Server/PropertySnapshot.Server.cs) validates its group independently. Both currently accept the same spelling as new content. Historical validation is independent of mounted packs and approvals. Keep these readers versioned if the author grammar changes.

Map IDs and door keys have [separate rules](PropertyGroups.md). For example, discovery and group lookup accept `DRN.OLD-TOWN` as a map name. Stored title keys and `TryBindDoors` require `drn.old-town`. Never apply map normalization to a group ID.

## Withdrawal and removal

For compiled product readers, call [Rp.Server.TryGetApprovedProducts](Products.md#current-host-listings) on each refresh. A failed read leaves availability unknown. A successful empty catalog has no listings. In both cases clear old labels, preserve holdings and retry with a fresh snapshot after recovery. Keep operator files private.

- **Jobs.** Revoke any [agenda review](JobAgendas.md) and remove its brief first. Remove even disabled approval entries and run `rp_jobs_refresh` successfully before retiring definitions. A missing mounted definition can fail refresh and leave its previous approval active. Disposing a compiled registration closes that job immediately. A [same-ID replacement](PressJobs.md#retire-and-reload-safely) requires a successful refresh with valid approval, even if the name and cap are unchanged.
- **Products.** Remove the [Bindery](Bindery.md) price entry and run `rp_shop_refresh` to withdraw the listing while keeping its registration. A zero stock limit stops sales but still requires a definition. Disposing the compiled registration invalidates the host listing immediately. An identical replacement requires another successful refresh. An earlier detached catalog cannot detect that change.
- **Properties.** Removing a group price and running `rp_property_refresh` can leave doors bound without a price. Retire the group and its markers together. Missing or extra markers reject binding and a failed same-map refresh can retain the prior snapshot. Confirm the result on a fresh scene. Neither operation transfers or deletes a saved title.

## Safe release sequence

Use the [dedicated host dependency check](PackDependencies.md) to validate proposed ID sets before and after removal. Verify companion mounts and approvals separately.

1. Back up the matching pack versions, operator files and server records. Check dependencies such as job agendas, vendor product references and map markers. Review any new provider before restoring an approval.
2. Withdraw the relevant host policy while the old definition is still present. Confirm the refresh succeeded before removing the old provider. Keep required vetoes installed while the feature remains available.
3. Dispose compiled registrations or unmount the old pack. Refresh again and inspect a fresh snapshot. Discard old views on unload. A rejected refresh can leave prior state active. Correct the inputs and retry before continuing.
4. To roll back, restore the matching definitions, bindings and required rules before reapplying reviewed policy. Changing an ID does not migrate existing records. Never rewrite a journal to repair a display lookup.
