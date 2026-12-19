# Food approvals

**No approvals by default.** The optional server file `darkrp/food-approvals.json` under `FileSystem.Data` maps product IDs to fullness points. The dedicated host reads it alongside the Needs policy on first join. Review the [backup requirements](NeedsPolicy.md#back-up-before-allowing-version-4-debits) before opting into version 4 debits. Approval alone never consumes or grants an item, lists a product for sale or changes a player’s fullness. The [Needs policy](NeedsPolicy.md) is separate.

## Prepare a private example

The [worked example](food-approvals.example.json) assigns 15 points to the [Orchard Tray apple](../Addons/OrchardTray/Assets/orchardtray/products/apple.drngood). The amount is illustrative. The pear is omitted and has no approved value.

- Copy the exact `ProductId`, including the namespace. Each side of the single dot must match `[a-z][a-z0-9_]{0,31}`. A display name or asset path cannot replace the ID.
- Give each ID one plain integer from 1 through 100. Omit the ID to withdraw it. Zero, quoted numbers, fractions, exponent notation and nested objects fail validation.
- Check the [schema](food-approvals.schema.json) and the original JSON. A schema tool can miss duplicate keys or accept integer-valued decimals. The reader rejects repeated IDs even when one uses a JSON escape.

The reader checks ID syntax only. A well-formed ID can pass even when its pack is absent. Compare the ID with the [author’s offline example](../Addons/Products.md#check-and-remove-orchard-tray-offline) before relying on the mapping.

## Compare two approval files offline

Run [Compare-FoodApprovals.ps1](Compare-FoodApprovals.ps1) in PowerShell 7 from the project root. Supply two explicit approval files and the local `.drngood` files to compare. Use private local copies only. The script reads these files and returns rows without writing files or contacting a game server.

```powershell
$guide = './Docs/Configuration'
$products = './Docs/Addons/OrchardTray/Assets/orchardtray/products'
$comparison = @{
    Before = "$guide/food-approvals.empty.json"
    Candidate = "$guide/food-approvals.example.json"
    Definitions = @("$products/apple.drngood", "$products/pear.drngood")
}
& "$guide/Compare-FoodApprovals.ps1" @comparison | Format-Table
```

Read `Change` and `Definition` together. A blank points cell means no approval in that file. `Unapproved` means a supplied product appears in neither file. `Removed` means it had a value only in the earlier file. `Missing` means the ID has no supplied definition, even if its point value is unchanged.

### What the comparison verifies

- **Approval files.** Both paths must exist and be readable. Use the empty object for an intentionally empty list. The script compares the decoded keys exactly. For example, `"orchardtray.\u0061pple"` matches `"orchardtray.apple"`. Including both in one object is a duplicate. Use `15` for fifteen points. The reader and comparison reject `15.0`, `15e0` and `"15"`.
- **Definition files.** Supply local `.drngood` JSON objects with a string `ProductId` in the exact format above. Duplicate top-level keys or duplicate product IDs across supplied files stop the comparison. Use `-Definitions @()` for a deliberately empty catalog. A mistyped filename is an input error.
- **Meaning of Present.** A matching ID alone is sufficient. Even `{"ProductId":"orchardtray.apple"}` reports `Present`. The script does not check `SchemaVersion`, `DisplayName` or `Description`, discover installed packs or verify catalog eligibility. Use the [product authoring guide](../Addons/Products.md) for content validation.

The comparison reads two explicit files independently. It has no stored approvals to preserve after a failure. The server reader accepts initial absence and can retain prior approvals after a rejected edit.

### Orchard Tray results and rollback

The command above reports `Added` for the apple at 15 points and `Unapproved` for the pear. Both definitions are `Present`. To rehearse a point change, use a private copy containing `{"orchardtray.apple":20}` as `Candidate` and the shipped 15-point example as `Before`.

| Inputs | Apple before | Apple candidate | Change | Definition |
| --- | ---: | ---: | --- | --- |
| Both product files | 15 | 20 | Changed | Present |
| Missing pack, explicitly pass `@()` | 15 | 20 | Changed | Missing |
| Restore both files and swap the two approval paths | 20 | 15 | Changed | Present |
| Compare the original 15-point file against the empty object | 15 | — | Removed | Present |

The pear disappears from the missing-pack comparison because neither approval file mentions it. To preview a rollback, reverse the two paths in memory. This leaves the files unchanged.

```powershell
$comparison.Before, $comparison.Candidate = $comparison.Candidate, $comparison.Before
& "$guide/Compare-FoodApprovals.ps1" @comparison | Format-Table
```

With the original empty-to-15 example, reversing the paths shows removal. With the 15-to-20 comparison, it shows a return to 15. A comparison never applies a rollback.

## Offline checks and recovery

Use one [FoodApprovals instance](../../Code/Roleplay/Configuration/FoodApprovals.Server.cs) with disposable storage. `TryReload(out string error)` replaces the whole list on success. `TryGetPoints(productId, out int points)` returns false and zero for an unlisted ID.

1. With no file, the first read succeeds with an empty list. It creates no file.
2. Load the worked example. Expect 15 for `orchardtray.apple` and no value for `orchardtray.pear`.
3. Change the apple to 20 and add a pear with 101 points. Expect the entire edit to fail. The apple remains at 15 and the pear remains unlisted. Read errors and deletion after accepting a file also preserve earlier approvals.
4. Restore a valid document or load the [empty object](food-approvals.empty.json) to clear all approvals. A blank file fails. Deleting a previously accepted empty file still fails on the same instance.
