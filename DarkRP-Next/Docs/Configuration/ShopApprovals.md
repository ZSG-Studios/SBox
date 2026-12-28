# Shop approvals and vendor pages

The dedicated host controls which products can be listed and at what price. A mounted vendor supplies a label and an ordered list of product IDs. It cannot approve products, set prices or grant inventory.

## First startup

For the [first-install checklist](FirstInstall.md#check-the-first-scene), leave `darkrp/shop-prices.json` absent. The dedicated host skips the startup refresh when the file is missing. It creates no price file and approves no products. With the required modules enabled, a ready player should see `No products listed.` from `rp_shop 1`.

If the file exists at scene initialization, the host attempts to load it with the available product definitions. After adding the file or changing packs or registrations, run `rp_shop_refresh` from the dedicated host console in the active gameplay scene. Player browsing does not load edits. A manual refresh requires a readable file even if the intended list is empty. Use `{}` to approve nothing.

## Set up Canal Stationery Stall

1. Mount [PaperMill](../../Examples/Addons/PaperMill/papermill_goods.sbproj) for the products and [PaperMillVendor](../../Examples/Addons/PaperMillVendor/papermill_vendor.sbproj) for the [stall](../../Examples/Addons/PaperMillVendor/Assets/papermillvendor/stalls/canal.drnvend). The regular shop works without a stall.
2. For a new shop, copy the [price example](shop-prices.example.json) to `darkrp/shop-prices.json` under server `FileSystem.Data`. For an existing shop, back up the file and merge both entries into the complete list. Each successful refresh replaces the full approval list.
3. In the dedicated host console, run `rp_settings_status` to check the selected map and switches. Run `rp_shop_refresh` in the active scene. Wait for `Shop definitions and price approvals refreshed.`
4. With a ready player profile, run `rp_shop 1` and then `rp_vendor papermillvendor.canal 1` in the player console. Allow at least a quarter second between requests. The shop lists up to three products per page in ID order. The private vendor page lists two at a time in the stall’s order.

| Stall order | Exact product ID | Unit cost | Maximum held per account |
| --- | --- | ---: | ---: |
| 1 | `papermill.postcard` | 5 | 50 |
| 2 | `papermill.notebook` | 25 | 8 |

With just the example prices, check private replies (**P**) for the notebook first in the regular shop and the postcard first under **Canal Stationery Stall (1/1)**. Page 2 of the regular shop returns `No listings on that page.` [Browsing](../Economy/Vendors.md) creates no quote, purchase or reservation. The server checks current terms and eligibility separately for purchases.

## Approval rules

- Match each price key to a product ID exactly. The stall ID goes in the vendor command. Both kinds of ID use two dot-separated parts, each matching `[a-z][a-z0-9_]{0,31}` with no spaces or case conversion.
- Each price entry requires exactly two plain integers. `Cost` accepts 1–2,147,483,647 and `StockLimit` accepts 0–2,147,483,647. Zero stock hides a product but still requires a valid definition and positive cost. Each account has its own ceiling. Reducing it leaves existing holdings intact.
- Check the [price schema](shop-prices.schema.json) and reject duplicate keys. Host discovery also checks unlisted definitions for invalid metadata and duplicate IDs across mounts and compiled registrations. Every price key must resolve.
- A [vendor resource](../Addons/Vendors.md) references 1–16 distinct products. Every reference needs a current matching definition and an active positive-stock listing, even on other pages. One invalid stall or duplicate vendor ID can prevent discovery of the entire vendor set.

## Total inventory limit for new shop purchases

Set `MaxInventoryUnits` at the top level of `darkrp/settings.json`. It accepts integers from 0 through 1,000,000. The default of `0` leaves the total unlimited. A positive limit counts all held units across products, including locked and delisted items. Lowering the limit leaves existing items intact. At or above the limit, further shop purchases are blocked until there is room. `MaxInventoryUnits`, `MaxInventoryStacks` and `MaxUnitsPerStack` also apply to picking up dropped items, returned drops and starting a process. Nothing already held is removed, and a drop that cannot come back yet stays owed until a later join with room.

For a ten-unit limit on one map, merge this into its [map override](README.md) at `darkrp/maps/<id>.json`.

```json
{ "MaxInventoryUnits": 10 }
```

Run `rp_settings_preview`, then `rp_settings_reload` and `rp_settings_status` on the dedicated host. Omitting the map key inherits the base limit. An explicit map value of `0` removes the total cap on that map. The active status line reads `MaxInventoryUnits = 0 (unlimited)` or shows the positive limit, for example `MaxInventoryUnits = 10`.

For an offline comparison, use [Compare-Settings.ps1](Compare-Settings.ps1) with `-Base`, `-Map` and `-All`. Find the `MaxInventoryUnits` row. A base limit of ten overridden by zero shows `Base = 10`, `Effective = 0`, `Origin = Map` and `Changed = False`. The effective value matches the shipped default, so the changes-only view omits that row.

The per-product `StockLimit` in `shop-prices.json` still applies independently. With the example prices, eight notebooks and one postcard leave room for one more postcard. A ninth notebook exceeds its product limit. At ten total units, another postcard exceeds the inventory limit even though its product limit is 50.

## Distinct products in inventory

Set `MaxInventoryStacks` at the top level of `darkrp/settings.json` or a selected map override. Use a plain integer from 0 through 1,024. Each exact product ID with a positive quantity counts once, including locked or delisted products. Zero-quantity entries use no slots. The default `0` leaves the number of stacks unlimited.

For example, merge these settings to allow two distinct products and ten units overall.

```json
{ "MaxInventoryStacks": 2, "MaxInventoryUnits": 10 }
```

With [City Market prices](shop-prices.city-market.json), three apples and one notebook use both stacks and four units. Another apple fits both limits. A first postcard needs a third stack. Lowering the stack limit to one keeps the apples and notebook. The shopper can still add to either existing stack subject to `MaxInventoryUnits`, the product's `StockLimit` and the usual purchase checks. Buying a new product requires the number of positive stacks to fall below the limit.

An omitted map key inherits the base value. Set `MaxInventoryStacks` to `0` on that map to remove only the stack limit. Run `rp_settings_preview`, `rp_settings_reload` and `rp_settings_status` on the host. Check for `MaxInventoryStacks = 0 (unlimited)` or the selected positive limit. A failed reload keeps the previous settings.

## Units per product

Set `MaxUnitsPerStack` at the top level of `darkrp/settings.json` or a selected map override. Use a plain integer from 0 through 1,000,000. The default `0` removes this cap. A positive value limits the quantity of each exact product ID after a new shop purchase. The product's own `StockLimit` still applies.

With [City Market prices](shop-prices.city-market.json), set `MaxUnitsPerStack` to `4`, `MaxInventoryStacks` to `2` and `MaxInventoryUnits` to `10`. A shopper holding four apples and one notebook can add three notebooks. A fifth apple exceeds the per-stack cap. If you lower the cap to three before the shopper buys anything else, they keep all four apples and can add two notebooks.

Omit the map key to inherit the base cap. Set it to `0` on the map to remove only this cap. Use `rp_settings_preview`, `rp_settings_reload` and `rp_settings_status` to confirm the positive value or `MaxUnitsPerStack = 0 (unlimited)`.

## Independent module checks

Characters, Economy, Commerce and Inventory all default to enabled. Both shop and vendor browsing require all four on the selected map. Characters also gates the ready player request, so disabling it can produce no reply. Vehicles is independent of this stall. The host can refresh approvals while a prerequisite is off. The success log confirms the catalog loaded. Check the effective switches and player replies separately.

Use `rp_settings_preview`, `rp_settings_reload` and `rp_settings_status` for switch changes. These commands leave price approvals alone. Disabling Commerce pauses the shop and stalls while preserving holdings. It also pauses vehicle listings. Inventory browsing remains available with Characters and Inventory enabled.

## When a listing can be purchased

After a rejected `rp_shop_refresh`, `rp_shop` can still display the last successful catalog. **New quotes and settlement both require a successful current refresh.** Vendor pages also close. Correcting the file alone leaves those actions unavailable. Run `rp_shop_refresh` and check the success log.

- `rp_buy papermill.notebook` requests a one-unit quote without a charge. The server checks the current approval and rediscovers the product. The mounted ID, schema version, display name and description must match the approved definition. Removing or changing the product can prevent a quote even while the previous listing remains visible.
- `rp_buy_confirm <code>` can spend money. A matching code is consumed before settlement and expires at 30 seconds. After addon purchase rules run, the server rechecks approval, mounted metadata, cost, stock limit and the original compiled registration before charging. A successful refresh with unchanged terms, definition and provider can preserve an unexpired quote. Withdrawing a listing, changing its approved terms or replacing its compiled registration invalidates the old quote. Restoring the original values does not revive it.
- A veto, unavailable approval or changed terms at settlement means no debit or inventory grant. The buyer, session, settings and inventory must still match. After a declined confirmation, review `rp_inventory` and request a fresh quote once the host has restored service.

## Diagnose a missing vendor

A shop refresh validates products and approvals. Vendor discovery runs separately on each vendor request, so a successful refresh alone cannot confirm that a stall works.

| Change | Regular shop | Vendor pages |
| --- | --- | --- |
| Refresh fails after an earlier success | Previous definitions and prices remain in the scene, subject to module checks and current compiled registrations. | All vendor pages close until a successful refresh. Fixing the file alone does not reopen them. |
| Omit the notebook key or set its limit to zero and refresh successfully | The postcard remains listed if still approved. | The stall cannot show even the postcard. A missing reference can block other stalls too. |
| Keep a price key but unload its product pack | Refresh fails because the definition is missing. An older shop snapshot can still list mounted content captured before unload. | Fresh discovery cannot resolve the product. A rejected refresh also closes vendor access. |
| Unmount only the stall | Product approvals remain intact. | Its next page request fails. Remounting a valid stall can restore the page if approvals remain current. |
| Dispose a compiled product registration | The old listing immediately stops resolving. Registering the same ID again needs a successful refresh. | A stall referencing the product cannot show a partial page. |

## Recover or withdraw approvals

Check the reason after `Shop refresh rejected. Listings unchanged.` before retrying. The loader omits raw read and discovery exceptions.

| Warning fragment | What to check |
| --- | --- |
| `Cannot read` | Confirm the file exists at `darkrp/shop-prices.json` under server DATA and the host can read it. |
| `Shop changed during discovery` | Confirm the active scene and current mounts. Let any other refresh finish, then retry in the active scene. |
| `Invalid darkrp/shop-prices.json` | Check JSON syntax, unique product keys and the [integer bounds](#approval-rules). Include both fields even for hidden listings. |
| `Product discovery failed` or `Invalid or duplicate product definition` | Check all mounted and compiled products for duplicate IDs, unsupported schemas or invalid metadata. Include unlisted products. |
| `Missing product definition for` | Match the reported ID to an installed product or active registration. Remove obsolete approvals even if their stock limit is zero. |

1. After a rejected refresh, treat previous prices as browsing information only. Quotes and settlement are paused until the next successful refresh. For an urgent shutdown, [pause Commerce](README.md#service-dependencies-and-temporary-shutdown) and verify the effective map settings before continuing.
2. Restore matching product packs, compiled registrations and the last working price file. For a planned product removal, first update or remove dependent stalls, remove the price key and refresh successfully before unloading the product. Refresh again after mount changes.
3. To withdraw every approval, save `{}` and run `rp_shop_refresh`. Refreshing with a blank or deleted file can leave old listings visible while blocking purchases. Even an empty object can fail if mounted definitions are invalid or duplicated. Confirm the success log.
4. Restore any temporarily paused switches when ready. Check both commands again. After a successful clear with the modules enabled, expect `No products listed.` from `rp_shop 1` and `Vendor unavailable.` from the example stall. After restoring both sample prices and refreshing, expect both products again. Verify a second player receives no copy of the stall reply.

If the shop succeeds but the vendor still fails, check **all** mounted stalls for duplicate IDs, references to hidden products and missing definitions. Compare the requested ID and page to the current resource. Existing console history cannot confirm that a new request succeeded.
