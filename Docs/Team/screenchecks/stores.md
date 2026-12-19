# Stores shot list
Commit the code is at: HEAD (Stores: dev store states in the commit after a38529c5; car lot c9809791; trade 91e8b52; shelves 1e2bd71)
UI-Matrix rows: "Store screen (counter)" and "Staff stock panel" are UI Commerce's. These shots are the world side: counter, clerk, shelves and their look prompt, trade, shipments, disabled products and the car lot.

Store states come from Business's dev toggles: `rp_dev_business owner 1` (owned, the clerk sells at the owner's markup), `rp_dev_business duty 1` (staff on duty: Staffed, the clerk leaves), `duty 0` (15 s grace, then the clerk is back). The log lines quoted below are `[drn.stores dev] …` in the console.

Store rows covered: B-15 (shots 03–05), B-17 (06–10), B-18 (07–08), R-56 (11–12), U4-09 (13–15), R-32 (16–19). R-31 can't be seen in the dev session (see the end).

## Setup (once)
- console: `rp_dev_session 1`, press Play, wait for the player to spawn on a map with a nav mesh (the downtown map has one; without one the clerk despawns instead of walking out: shot 04 then shows "despawns (no nav mesh here)").
- Open a store screen without pressing Use (run_csharp; `GameManager.RequestStoreOpen` is internal, so run it from the game assembly):
  ```csharp
  var site = DarkRPNext.DrnStoreSite.In( Game.ActiveScene ).First( x => x.SiteId.StartsWith( "dev." ) );
  GameManager.RequestStoreOpen( site.SiteKey );
  ```

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | World · general store, city-run | `rp_dev_store general` | Counter model about 96 units in front of you, facing you; log "placed Test general store (dev.general)…" then "the clerk is at the counter". Assets' clerk stands about 20 units behind the counter, facing you. No floating text anywhere |
| 02 | Store screen · city prices | open with the run_csharp above | UI Commerce's store screen lists Apple, Bread, Large water, Coffee, Medkit and Notebook at their dev prices plus 25 % (Apple $6) |
| 03 | World · staff go on duty | `rp_dev_business owner 1`, `rp_dev_business duty 1` | Log "Grace -> Staffed" (or "OwnerAway -> Staffed") and "staff on duty: the clerk walks out the back"; the clerk turns and walks away behind the counter (shoot mid-walk, about 1 s after) |
| 04 | World · clerk gone | wait 10 s after 03 | Log "the clerk is gone (reached the back / 10 s up / blocked)"; nobody behind the counter |
| 05 | World · clerk back after grace | `rp_dev_business duty 0`, wait 16 s | Log "Staffed -> Grace" then "-> OwnerAway"; the clerk is back behind the counter |
| 06 | World · shelf placed | `rp_dev_business duty 1`, `rp_store_restock goods.apple 20`, `rp_store_price goods.apple 7`, `rp_store_shelf goods.apple` | Shelf model about 80 units in front of you, facing you; log "placed a goods.apple shelf". No label floats above it |
| 07 | Look prompt · shelf, staffed | look at the shelf from 06 (it is in front of you) | HUD's use prompt reads "Apple" over "$7 · 20 left"; nothing written in the world |
| 08 | Look prompt · shelf, grace | `rp_dev_business duty 0`, look at the shelf within 15 s | The prompt reads "Apple" over "Not selling right now" |
| 09 | Store screen · trade offer | `rp_dev_business duty 1`, `rp_store_trade x goods.apple` | Log "offered Apple for $7 to yourself; buy it within 60 s from anywhere"; the store screen opens with only the Apple row |
| 10 | Store screen · trade bought from afar | walk about 400 units away (or teleport with run_csharp), buy the Apple on the screen from 09 | The purchase completes (no "Move closer to the counter."); stock drops to 19 |
| 11 | Store screen · product disabled | `rp_dev_business duty 0`, wait for the clerk, `rp_dev_store_disable goods.bread`, open the store screen | Log "goods.bread is off the test store; disabled: goods.bread"; the screen has no Bread row; the others are unchanged |
| 12 | Store screen · product back | `rp_dev_store_disable goods.bread 0`, open the store screen again | Bread is listed again |
| 13 | Log · restock becomes an order | `rp_dev_business duty 1`, `rp_dev_store_ship 1`, `rp_store_restock goods.bread 10` | Log "Ordered 10 × Bread for $130 ($50 shipping). A courier brings it to the store, or your staff can collect it at the depot. …" (8 × 10 + 30 + 2 × 10) |
| 14 | Staff stock panel · on order | UI Commerce's stock panel for business `dev.store`, or `rp_store_stock` | Bread is still at 0 in stock (it is on its way) |
| 15 | Staff stock panel · shipment arrived | `rp_dev_store_ship arrive`, then `rp_store_stock` | Log "shipment arrived: 10 × goods.bread; 10 in stock"; the stock list shows Bread · 10 left. Then `rp_dev_store_ship 0` |
| 16 | World · car lot, clerk selling | `rp_dev_business duty 0`, `rp_dev_business owner 0`, `rp_dev_store car` | Counter in front of you; about 520 units to its side (the counter's right) a row of 3 bays: the Buggy in an end bay, nose toward you, and bollards every 120 units along the front edge, with an opening in the middle. The dev lot has no sign. Log "lot shows drn.buggy" |
| 17 | World · display car is locked | press Use on the Buggy (needs a key: not seen), or run_csharp: `Game.ActiveScene.GetAllObjects( true ).Where( o => o.Name.StartsWith( "drn_store_lot_car" ) ).SelectMany( o => o.Components.GetAll<Component>( FindMode.EverythingInSelfAndDescendants ) ).Select( c => c.GetType().Name ).Distinct()` | The list holds only ModelRenderer and ModelCollider: no Rigidbody, seat, chair, wheel or vehicle component |
| 18 | World · lot empty while staffed with no stock | `rp_dev_business owner 1`, `rp_dev_business duty 1` | Log "lot shows no cars"; the Buggy is gone, the bollards stay |
| 19 | World · lot after restocking a car | `rp_store_restock drn.buggy 1` | Log "lot shows drn.buggy"; the Buggy is back in the same bay within a second |

## Buttons to click (through their handlers)
- Store screen Buy on 10 (trade row) and on 02 (any row); the "Offer to player" button is UI Commerce's (their list).

## Not seen here (needs real keys, focus, a second player or a dedicated server)
- Pressing Use on the counter, clerk or a shelf (real key). The run_csharp open covers the screen; the prompt shots (07, 08) only need the look.
- R-31, addon store sites: `DrnStoresApi.RegisterSite` runs on a dedicated host only. Steps are in Docs/QA/LocalRun-Checklist.md (asked QA v2).
- B-17 trade with a real second player, U4-09 with a real courier delivery, and the host clerk walk at the downtown stores: LocalRun rows (asked QA v2).
- The downtown built-in stores (Ammonation, Parker's, Corner Shop) spawn on a dedicated host only; same LocalRun rows.
