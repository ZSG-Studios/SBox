# Stores

Stores role. Plan: [Docs/Business-Plan.md](../../../../Docs/Business-Plan.md), section 2.

## What works now (step 1: city stores)
- **Sites.** A store is a networked counter object (`DrnStoreSite` + `DrnStoreUse`) that the host spawns per site in `darkrp/stores/<map>.json`. With no file, a map uses its built-in list (`thieves.rpdowntown3t`: the Ammonation gun store, Parker Building Materials and the Corner Shop, plus Eastside Guns, North Market and an armour shop from Downtown's second survey, not yet walked in game, and a car dealer desk, Downtown Motors, with no lot: bought cars go to the garage). Staff (Admin) place and remove sites in game, and each change rewrites the file. The editor dev session places the same built-in counters and clerks (local, city run).
- **Use.** Pressing Use on the counter, or on the clerk NPC once one is configured, asks the host to open the store. The host checks a live, ready buyer, eye range (`DrnStoreRules.UseDistance`, 160 units) to the counter, and a clear line of sight. Only the counter and its clerk may be in the way.
- **Prices.**
  - Rows come from the shop's approved listing (`ShopStartup.TryGet`: the base price and holding limit). They are filtered by the kind's item categories (`DrnStoreRules.Categories`), or by the site's own `Products` list.
  - Price = base + markup %, with the markup rounded half up. City stores use +25%; owner-away stores use the owner's markup (0–75, default 25).
- **Buying.** The buyer reviews one unit and gets a single-use code. Confirming re-checks everything, then settles with `Accounts.TryPurchase` (one journal row, cash first then bank, like the Shop) and publishes `PurchaseEvents`.
  - For new sales, `IStoreBusiness` credits the markup to the city treasury (city store) or business account (owner away) using a distinct settlement receipt reversibly derived from the buyer's purchase receipt. The base price is a wholesale sink. Never recredit an earlier sale under a derived receipt.
- **Handover.** `DrnStoreRules.Next`:
  - Staff on duty → Staffed: the NPC leaves.
  - Last staff member off → Grace (`GraceSeconds`, default 60).
  - When the grace period ends, the NPC returns as City or OwnerAway.
  - Owner and on-duty answers come from Business through `IStoreBusiness`. Until Business binds, every store is a city store and the markup is not credited anywhere.


## Staffed stores (step 3)
- **Who serves.** While Business reports staff on duty (`Staffed`), the clerk stops serving and walks out the back on the nav mesh (despawning there, after 10 s, or at once when blocked or with no nav mesh). The nearest on-duty staff member that Business allows to sell (`IStoreStaffBusiness.CanSell`: Sell, on duty, open, ledger ready), alive and within `DrnStoreRules.StaffServeDistance` (600 units) of the counter, serves each customer and earns the cut. The buyer is never their own seller. Nobody to serve: `NoStaff`.
- **Stock.** Each store keeps a stock book at `drn_stores/<site>/<seq>.json` in the host's data folder. Rows are write-once and keyed by receipt: Restock (+units), Sold (-1) and Price. A book that can't be read stops staffed sales for that store (NPC sales go on) and is retried every 30 s. A store holds at most 10,000 of one product.
- **Prices.** In a staffed store only stocked products are listed, with their units. The price is the staff price, or the owner markup until staff set one, always between the shop's base price and base + `StaffMaxMarkup`% (store file, default 100).
- **A staffed sale.**
  1. The buyer pays and gets the item through `Accounts.TryPurchase`.
  2. One unit leaves the stock book.
  3. The stock book keeps the purchase receipt. `CreditSaleOnce` uses a separate, reversibly derived settlement receipt for the sale and all retries. The city receives tax, the seller gets a cut and the business receives the rest.
  - A credit that fails is retried every 10 s, up to 30 tries, even after the seller leaves (then without a cut). It stops when Business refuses, and anything that never lands is logged with the receipt.
- **Restock.** Bought wholesale at the shop's base price from the business account (`PayWholesale`, Stock permission, on duty), then journaled by the same receipt. Up to 500 units per order.
- **Shelves (`DrnStoreShelf`).** Staff with Stock permission place shelves for listed products within 600 units of their counter, up to 12 per store. Shelves are saved in the store file under the site's `Shelves`. Looking at one shows the product name, then "$price · n left" (NPC modes: "$price"; out of stock; "Not selling right now"). Using one opens the store; customers can open it from any of its shelves. Model: `models/drn/store/shelf.vmdl`.
- **Physics safety.** Counters, clerks and shelves carry `drn_fixture`, so they can't be damaged, picked up with the physgun or pushed.

## Car dealer (step 5)
- **What it sells.** A `car` store sells the cars in the store file's `CarPrices` (model id → base price; default the hatchbacks at 2500 and the pickups at 3200) that `OwnedVehicleModels` knows. A site's `Products` list narrows it further. The NPC sells at the markup; staffed dealers sell from their stock book (restock buys cars wholesale at the base price).
- **Paying.** Cars aren't Shop items, so Business takes the money in one entry by the sale receipt (`IStoreDirectSale`: `PayNpcSale`, or `PaySale` with the seller's cut; the buyer pays cash first, then bank). Until Business implements it, car stores answer Unavailable and charge nothing.
- **Delivery.** `GameManager.GrantVehicle` puts the car in the buyer's garage by the same receipt; they take it out from M → Garage. Garage room (10 cars) is checked before charging. A grant that fails for storage is retried every 10 s, up to 30 tries; anything that can't be delivered is logged with the receipt for a refund.
- **Screen.** Car rows go through the same store API: `Limit` is the garage size and `Held` the cars owned.
## Not done yet
- **Clerk NPC.** By default the clerk is Assets' idle outfit `prefabs/drn/npc/outfit_clerk.prefab`: kinematic, no behaviour, tagged `drn_fixture`. `ClerkPrefab` can name another prefab, or `""` to sell from the counter alone. Server's `DrnBusinessNpc : BaseNpc` can become the behaviour later.
- **Default sites on rpdowntown3t.** These need an editor survey of the storefronts.
- **Business adapter overrides.** Business implements `IStoreStaffBusiness` (fecf94c); its `CreditSaleOnce` override (Credited, Retry or Refused) is requested.
- **Store screen.** UI Commerce owns it. Its API is listed below.

## Addon store sites (`DrnStoresApi`, host)
- `DrnStoresApi.RegisterSite( addonId, id, kind, title, position, yaw, products = null )` adds or replaces a store site at runtime and returns null, or the reason it refused. The site is validated exactly like a site in the store file.
- `UnregisterSite( id )` and `UnregisterAddon( addonId )` remove sites.
- Addon sites are never written to the store file, and staff can't save shelves on them. A store-file site with the same id wins. The map's cap of 48 sites counts store-file sites first. Nothing spawns while stores are off for the map.
- The stores respawn on the next store tick after a change. Addons wraps the API as `Rp.Stores`.

## Client API (`GameManager`, Shared/GameManager.Stores.cs)
| Call | Answer |
|---|---|
| `RequestStoreOpen(site)` (sent by Use) | `StoreOpened(DrnStoreSnapshot)` or `StoreRefused(site, refusal)` |
| `RequestStoreReview(site, productId, request)` | `StoreReviewReply(request, productId, price, code)` or `StoreRefused(request, refusal)` |
| `ConfirmStorePurchase(code)` | `StorePurchaseResult(code, bought, refusal, productId)` |
| `CancelStoreReview(code)` | none |

`DrnStoreRules.Reason(refusal)` gives the English text. The snapshot's `Mode` tells the screen who serves the store. In Staffed mode the rows are the stocked products, each with `Stock` (units left; -1 in NPC modes). In Grace and Closed modes the list is empty.

## Server owner file: `darkrp/stores/<map>.json`
```json
{
  "Enabled": true,
  "GraceSeconds": 60,
  "StaffMaxMarkup": 100,
  "CarPrices": { "drn.hatchback": 2500, "drn.pickup": 3200 },
  "GunPermit": false,
  "TradeSeconds": 60,
  "TradeDistance": 200,
  "DisabledProducts": [],
  "ClerkPrefab": "prefabs/drn/npc/outfit_clerk.prefab",
  "CounterModel": "models/drn/store/counter.vmdl",
  "Sites": [
    { "Id": "downtown.gun1", "Kind": "gun", "Title": "Downtown Guns", "Position": [-2270, 900, 0], "Yaw": 90,
      "Group": "downtown.bldg_001", "Products": [],
      "Shelves": [ { "Product": "<product id>", "Position": [-2250, 960, 0], "Yaw": 270 } ] }
  ]
}
```
- `Kind` is one of: general, gun, hardware, armour, car.
- `Yaw` is the direction the counter faces: the customer side. The clerk stands 20 units behind the counter origin (the counter model's back edge; its front face is 24 units toward the customer).
- `Products` (optional) replaces the kind's categories with an exact list.
- `Group` (optional) is the property group of the building; the business follows its title owner.
- `Shelves` (optional, up to 12, each within 600 units of the counter) is read only once, to migrate older files. Shelves staff place are runtime data in `drn_store_shelves/<map>.json` (site id → shelves). The first load on a map without that file moves the store file's shelves there; after that, the shelf file alone decides, and saving sites drops `Shelves` from the store file.
- `StaffMaxMarkup` (0 to 200, default 100) caps staff prices at base + that percent.
- `MapCounter` (optional, default false): the map already has a counter here, so the site's counter model isn't drawn; its collider stays as the invisible spot players Use.
- `Lot` (optional, car stores only): `{ "Position": [x, y, z], "Yaw": 0, "Bays": 4 }`, within 2000 units of the counter; Yaw faces the street. The lot sign stands at Position. A row of bays (300 units apart, centred on the sign) parks 320 units behind it, and lot bollards line the street edge 90 units in front, open 120 units either side of the sign. Each bay shows a locked display car (the vehicle prefab's looks only: no seat, no physics, no physgun) for what the dealer sells now: the priced cars while the clerk sells, the cars in stock while staff run it, none while closed. The display follows stock within 2 s. Only the anchor comes from the map, so moving the lot moves all of it. Bought cars still go to the garage.
- `GunPermit` (default false): when true, gun stores refuse buyers without Government's "gun" permit (police, the Mayor, or the City Hall desk while no police are on duty: `rp_permit_apply gun`).
- `TradeSeconds` (10-600, default 60) and `TradeDistance` (50-600 units, default 200): how long a staff trade offer lasts and how close buyer and seller must stand.
- `DisabledProducts` (up to 256 ids): Shop products and car models that no store on this map lists, quotes or restocks, whatever the Shop or `CarPrices` say.
- A malformed file is not used: the previous config stays and the log says why.

## Commands
- **Staff (Admin) on a dedicated host:**
  - `rp_store_add <kind> <area.name> ["Title"]`: look at the floor where the counter goes. It faces you.
  - `rp_store_remove <id>`, `rp_store_list`, `rp_store_reload`.
- **Store staff (on duty, inside their store):**
  - `rp_store_stock`: stock, prices and price limits.
  - `rp_store_restock <product> <units>`: buy stock wholesale from the business account (Stock permission).
  - `rp_store_price <product> <price>`: the staffed price (Prices permission).
  - `rp_store_shelf <product>`: look at the floor where the shelf goes; it faces you (Stock permission). `rp_store_unshelf`: look at a shelf to remove it.
  - `rp_store_trade <player> <product>`: sale by trade. Offer a stocked product to a player within `TradeDistance` (200) units of you (Sell permission, staffed store, not cars). Their store screen opens with that row, and for `TradeSeconds` (60) they can buy it where they stand, with you as the seller.
- **Editor dev session:**
  - `rp_dev_store [kind]` places a test store in front of you.
  - Owner, on duty and markup follow Business's dev toggles: `rp_dev_business owner|employee|duty 0|1` and the Dev General Store's markup (`GameManager.DevBusinessState`).
  - The grace period is 15 s in the dev session.
  - With `rp_dev_business owner 1` and `duty 1` the test store is staffed by you: `rp_store_restock`, `rp_store_price`, `rp_store_shelf`, `rp_store_unshelf` and `rp_store_stock` work on it (wholesale is only logged), and buying takes a unit from its stock.
  - `rp_dev_store car` places a test car store that sells the dev Buggy into a pretend 10-car garage (logged). While staffed, `rp_store_trade x <product>` offers you that product: the store opens with that row, and you can buy it from anywhere for 60 s. It also lays out a 3-bay lot to the counter's right with bollards and the Buggy on display (gone while closed or out of stock when staffed).
