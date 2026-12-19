# Browse a vendor privately

With [PaperMill and PaperMillVendor](../Addons/Vendors.md) mounted and [both example prices](../Configuration/shop-prices.example.json) approved, enter this in the player console.

```text
rp_vendor papermillvendor.canal 1
```

The page defaults to 1. The requesting player's private reply includes the following listing after their usual status.

```text
Canal Stationery Stall (1/1)
Canal postcard (papermill.postcard) — $5 each, limit 50
Pocket notebook (papermill.notebook) — $25 each, limit 8
```

Use the exact lowercase vendor ID. The heading shows the current and total pages. Each page lists up to two products in the author's order. A stall supports 1–16 products, so at most eight pages exist. The limit is the maximum quantity of that product an account may hold. Browsing creates no purchase quote, reservation, payment or inventory change.

## Read the stall in front of you

Aim at a marked stall and enter `rp_vendor_near` or `rp_vendor_near 2` for the second page. The only argument is the optional page. The dedicated host identifies the caller and traces from the living player's eyes, ignoring the player's own hierarchy. An eye offset over 100 units, a ray starting inside solid geometry or a first hit beyond 110 units prevents a listing. A wall, child collider or other object in front blocks the stall.

Place one active [Vendor Marker](../Addons/Vendors.md#optional-map-marker) on the exact object the trace will hit. For the example, set Vendor Id to `papermillvendor.canal`. The object must be an active descendant of the single loaded launch map. The map root, outside copies and markers on adjacent objects cannot substitute. Even a second active marker with an invalid ID makes the target ambiguous.

Nearby reads share the shop's per-session request cooldown, private reply route, approvals and two-row format. Wait at least a quarter second between page requests. Losing the map or a required approval prevents the next listing. The explicit ID command remains available independently of marker placement. Neither command grants special purchase privileges.

## Operator setup

- Characters, Economy, Commerce and Inventory default to enabled. All four must be active on the dedicated host. After a successful settings reload the next request uses the current switches. Disabling any of them withholds the listing. Restoring them permits a fresh check.
- Supply approved IDs and positive integer prices in `darkrp/shop-prices.json` under host data. A stock limit of zero disables that product. After changing products, compiled registrations or prices, run `rp_shop_refresh` from the authorized host. The shop reads the file at startup or refresh. Player requests cannot reload it.
- A rejected refresh leaves existing shop decisions intact and suppresses vendor pages until a successful refresh. Check host diagnostics, correct the configuration and retry. A changed product definition or replacement compiled registration needs fresh approval even when its ID matches.
- Every request rediscovers products and stalls. A duplicate vendor, invalid vendor batch or unavailable reference can block the whole display. Withdrawing an off-page product also invalidates the requested page. Unmounting only the stall leaves the regular shop intact. Existing console history remains visible to its recipient.

## Integration and QA

The host calls `ShopCatalog.BrowseVendor(string vendorId, int page)` on its scene-owned catalog. The method returns one string. Invalid inputs or unavailable content return `Vendor unavailable.` without reflecting user input, storage errors or paths. The [command adapter](../../Code/Roleplay/Modules/Commerce/Server/GameManager.Shop.Server.cs) handles caller validation, throttling and private delivery. It can reject a request before catalog lookup or send usage guidance for malformed arguments.

1. Join as two players. Have only A request the example. Verify A receives one reply in the shown order and B receives none. Repeat after reconnect. Old connections and stale route tickets must yield no delivery.
2. Try mixed case, extra whitespace, unknown IDs, zero, negative, excessive and out-of-range pages. Expect no rows. With three approved products, verify page 1 shows two and page 2 only the third.
3. Remove the third product while reading page 1. Replace a compiled product with an identical registration. Expect no rows until the complete set is available and refreshed. Check missing, duplicated and remounted stalls.
4. Set a limit to zero and refresh. Restore the limit with a changed cost and refresh again. Verify disappearance and the new price. Reject malformed pricing, verify vendor suppression and confirm that the normal shop retains its last accepted policy.
5. Toggle each prerequisite off and on. Confirm no listing while disabled, no purchase event, unchanged balances and holdings, and no new journal rows across all requests.
6. Aim at the example stall at exactly 110 units and compare the private reply with the ID lookup. Repeat just beyond range, behind an obstruction, while dead and with a duplicate marker. Expect no listing. Verify a request immediately following a shop read is throttled.
7. Unload or replace the launch map, move the marker to a parent or withdraw a product during lookup. Expect no stale page. Restore the complete setup and verify the next allowed read uses the current prices.
