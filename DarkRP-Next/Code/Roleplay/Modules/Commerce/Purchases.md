# Buying one item

## Preview and confirm

1. Run `rp_shop` in the console. Copy the exact product ID from an approved listing.
2. Run `rp_buy papermill.notebook` if that item is listed. Check the ID and price in your private quote. This step spends nothing and reserves no stock.
3. To buy one unit, copy the entire `rp_buy_confirm <code>` command from that quote within 30 real seconds. To decline, let it expire. A new quote replaces the old one.
4. Check `rp_inventory` for the item and `rp status` for your balance. Allow at least a quarter second between commands because they share a cooldown.

With the example prices and a starting balance of $500, one notebook costs $25 and leaves $475. The limit of eight notebooks applies separately to each account. Use the price shown on your own server.

## If confirmation is uncertain

**Check your inventory and balance before requesting another quote.** A fresh quote can authorize another purchase. Repeating the same confirmation cannot buy a second unit. An unavailable code alone does not tell you whether the first request succeeded.

If a disconnect interrupts confirmation, reconnect and check both values. A purchase recorded before the reply was lost will appear once. Report missing or inconsistent results to the operator before buying again. Include the product ID, approximate time and expected balance change.

A quote expires at 30 seconds. It also becomes invalid after reconnect, a profile change such as a payment, or a settings snapshot change. The server checks the approved product and price again at confirmation. A changed definition, changed cost or holdings limit, disabled listing, or withdrawn approval prevents settlement. A rejected catalog refresh retains the last approved snapshot.

## Operator recovery

Purchases require a dedicated host, a ready online buyer and enabled Characters, Economy, Commerce and Inventory modules. Only the exact product ID goes into the quote request. The server chooses the cost, limit and receipt. The single-use code is separate from the receipt. Replies use the buyer's private channel.

One create-only version 2 row in `drn_profiles/<account>/<sequence>.json` records the debit, resulting balance, product ID and receipt. A complete valid row restores one unit even if the product later disappears. Existing version 1 credits and transfer intents retain their formats. Pending quotes are discarded on restart.

On an uncertain write, the buyer's session closes. A normal reconnect replays storage. If recovery fails, stop the writer and preserve both `drn_profiles` and `drn_transfers` from the same point in time before investigation. Use a reader that understands version 2. Do not remove individual rows, reset the account or restore only one journal. A partial or conflicting row requires reconciliation against a consistent backup before reopening the affected account. A malformed global transfer intent can affect all accounts.
