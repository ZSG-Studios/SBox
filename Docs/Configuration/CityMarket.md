# City market collection example

Use the [four goals](collection-goals.city-market.json) and [matching English and French labels](inventory-labels.city-market.json) together in a disposable setup. The [single harvest example](collection-goals.example.json) remains available separately.

## Prepare a disposable city

1. Back up the policies you plan to replace under dedicated server DATA. For checklists with existing holdings, keep Characters and Inventory enabled and use an active player with a ready profile. Copy the labels to `darkrp/inventory-labels.json` and the goals to `darkrp/collection-goals.json`. Labels work independently. Goals start disabled.
2. To source all three products through the shop, also enable Economy and Commerce. Mount [Paper Mill](../../Examples/Addons/PaperMill/papermill_goods.sbproj) and [Orchard Tray](../Addons/OrchardTray/orchardtray_goods.sbproj). Copy the [complete City Market prices](shop-prices.city-market.json) to `darkrp/shop-prices.json`. This replaces the entire approval list. Keep the [Paper Mill](shop-prices.example.json) and [Orchard Tray](../Addons/orchardtray-shop-prices.example.json) price files for separate single-pack setups.
3. Run `rp_shop_refresh` on the dedicated host in the active scene. Confirm `Shop definitions and price approvals refreshed.` before checking `rp_shop 1` as a player. A failed refresh can leave older listings visible. Follow [shop recovery](ShopApprovals.md#when-a-listing-can-be-purchased) before relying on the prices.
4. Set `Enabled` to `true` in the test copy of the goals. Under **Inventory · Needs**, choose **Show goals** and press P. Expect Fruit stall, Market gazette and Postcards from the canal. Choose **Next group**, then **Show goals** for goal 4, Market tour. It requires one of each product.
5. Restore the backups or use `{}` for any previously absent policies. Refresh the shop again if its file changed. Deleting an accepted file can cause refresh failure.

## Try per-product source hints

Use the [enabled stationery example](collection-goals.sources.json) as a separate disposable `darkrp/collection-goals.json` in place of the four-goal file. It pairs the [pocket notebook](../../Examples/Addons/PaperMill/Assets/papermill/products/notebook.drngood) and [canal postcard](../../Examples/Addons/PaperMill/Assets/papermill/products/postcard.drngood) with the [Canal Stationery Stall definition](../../Examples/Addons/PaperMillVendor/Assets/papermillvendor/stalls/canal.drnvend). The hints give directions only. They do not verify a stall on the map, approve a purchase or report prices or stock.

For each goal, use exact `Targets` keys in `Sources`. Each optional `FrenchSources` entry needs an English line for the same ID. French readers get the translated notebook hint and the English stall name for the postcard. Omit both entries for a product to leave its source blank. Each line accepts 1–48 plain UTF-16 units. The [schema](collection-goals.schema.json) checks the shape. The server also rejects unknown target keys, duplicate IDs and translations without a matching base. Restore the previous file or use `{}` to disable goals.

## Check prices and holdings

| Product ID | Unit cost | Holding limit | Units for all four goals | Cost from empty |
| --- | ---: | ---: | ---: | ---: |
| `orchardtray.apple` | 5 | 8 | 2 | 10 |
| `papermill.notebook` | 25 | 8 | 1 | 25 |
| `papermill.postcard` | 5 | 50 | 3 | 15 |

Market tour alone costs 35 from empty. All four goals together cost **50** because the same holdings count toward multiple goals. Checking a goal consumes nothing and grants no reward.

For the planned budget browser, compare the inclusive maximum against each **unit cost**. With only this sample approved, use these expected results for offline checks.

| Maximum | Matching products |
| ---: | --- |
| 4 | None |
| 5 | Red apple and canal postcard |
| 24 | Red apple and canal postcard |
| 25 | All three, including the pocket notebook |

A maximum of 5 includes both listings even though buying one of each costs 10. The filter makes no balance or purchase guarantee.
