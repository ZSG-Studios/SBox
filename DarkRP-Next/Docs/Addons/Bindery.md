# Bindery bookmark shop

Compile [BinderyBusiness.Server.cs](../../Examples/Addons/Compiled/BinderyBusiness.Server.cs) and [BinderyProducts.cs](../../Examples/Addons/Compiled/BinderyProducts.cs) together once in the parent game's trusted source. Preserve the server suffix. The second file supplies the public linen bookmark definition. The first registers it for the dedicated gameplay scene. Keep the adapter and host prices outside public packs and scripts.

## Enable on a private host

1. Enable Characters, Economy, Commerce and Inventory. Start with no price for `bindery.bookmark`. After scene startup look for “Registered bindery.bookmark” on the host. Registration supplies metadata only.
2. Merge [the price example](bindery-shop-prices.example.json) into `FileSystem.Data` at `darkrp/shop-prices.json`. The file is a complete example for a bookmark-only shop. Preserve unrelated entries. The example charges 7 per bookmark and allows each account to hold up to 4.
3. Run `rp_shop_refresh` on the dedicated host after registration. Shop startup may run first. Wait for “Shop definitions and price approvals refreshed.” A rejected refresh does not install the candidate.
4. Browse `rp_shop` as a ready player. Check subsequent pages for **Linen bookmark** with ID `bindery.bookmark`, price 7 and limit 4. The adapter adds no purchase command and never writes to inventory or balances.

## Remove or replace the business

1. Remove the entire `bindery.bookmark` entry from the price file. Use `{}` for an otherwise empty shop. A zero `StockLimit` pauses sales but still requires the definition on refresh.
2. Run `rp_shop_refresh` and verify success and absence from `rp_shop`. A rejected refresh can leave the old row visible while the host blocks new quotes and confirmations. Correct the file or conflicting definitions and confirm a successful refresh before proceeding.
3. Retire the scene and remove the adapter from the next build. Scene disposal releases the registration. If a registration disappears unexpectedly, the old shop snapshot stops resolving it. Even an identical replacement needs a fresh successful refresh. A refresh alone cannot rerun failed scene registration.

## Collisions and saved items

Keep exactly one source for this ID. A second compiled registration or a mounted `.drngood` with the same ID can reject registration. A collision introduced later rejects refresh even when the product is unpriced. Existing valid registrations survive that rejection. Remove the conflict, restart the scene if registration failed, confirm the intended provider and then refresh. Price approvals are keyed by ID, so review the source before restoring approval.

An account holding two bookmarks should still see `bindery.bookmark × 2` in `rp_inventory` after removal. The inventory page displays saved IDs and counts independently of the shop. Preserve that record and never reuse the ID for a different product. Restore the original definition, its approved price and a successful refresh to sell it again. No migration, refund or replacement item is implied.

## Two buyers with outstanding quotes

Use two ready accounts with at least 14 each, no bookmarks and no additional purchase veto. Keep the same sessions throughout. Allow at least 0.25 seconds between requests per account. Confirm each quote before 30 seconds elapse so expiry cannot explain a refusal. Each buyer uses only their own private code. A new `rp_buy` replaces that buyer’s pending quote.

1. Both buyers request `rp_buy bindery.bookmark`. Verify no debit. Refresh the unchanged shop and have each buyer run `rp_buy_confirm <code>`. Expect one bookmark and a debit of 7 each. Replaying either code must have no effect.
2. Both request new quotes. Withdraw the price and refresh successfully. A confirms while the listing is absent. Restore the price, refresh successfully and have B confirm the original quote. Both attempts must fail even though B sees the same item and price again.
3. In a disposable same-scene fixture, repeat with the price left in place. Define `PRESS_BINDERY_MANUAL` to exclude automatic startup. Retain the handle from `BinderyBusiness.TryRegister` and dispose it after issuing both quotes. A confirms while the provider is absent. Register the identical product again. Verify it stays hidden until a successful refresh. B then confirms the old quote. Neither attempt may change holdings, balances or purchase receipts.
4. Request fresh quotes and confirm in reverse order. Each account should now have two bookmarks and a total debit of 14. Retire the listing and check the saved quantities again after reconnect and restart.

The linked simulation covered separate private replies, registration replacement and reopening saved profiles. Real network delivery, hot unload and durable recovery still require dedicated verification.
