# U5-20: inventory, equipment, armor, hotbar and persistence test matrix

The five areas of `Docs/UI-Plan.md` section 38, one line per required scenario. Written 23 Dec by reading test sources and
scripts. **No suite or script was run for this list**, so "covered" means a check exists, not that it passes today.
Two-player steps marked (MP) have not all run; shots count only after someone judges them.

Suites are folders under `ServerTests/`. Scripts are under `Tools/Multiplayer/`.

## Inventory

| Scenario | Offline | Shot step | Gap |
|---|---|---|---|
| Empty | `InventoryCategories`, `InventorySlots` | none | No shot of an empty inventory or empty category |
| Full | `ItemDrops` (full list refuses), `InventorySlots` (page cap) | none | No shot of a full inventory |
| Filtered | `InventoryCategories`, `InventoryJourney` | none | No shot of a filter or search |
| Stale | `InventorySlots` (request against older slots changes nothing) | none | |
| Partial loading | `InventoryCategories` (failed read keeps the tab for Retry) | none | Loading and failed states are never shot; a half-arrived page is not checked |
| Protected items | `ItemDrops` (job gear and starting tools), `InventorySlots` (job gear) | none | No shot of a blocked Drop and its reason |

## Equipment

| Scenario | Offline | Shot step | Gap |
|---|---|---|---|
| Eligibility | `InventorySlots` (job change stores ineligible item) | none | No shot |
| Incompatible slots | `InventorySlots` | none | No shot of a refused drag |
| Swap | `EquipmentRules` | `Scenarios/63-equipment` (MP) | |
| Removal | `InventorySlots` | `63-equipment` (MP, change of vest) | Plain unequip back to the grid has no shot |
| Appearance and effects | `InventorySlots` (effects, resistances) | `63-equipment` (MP, armour value) | **Appearance on the player is not checked at all**; no armour item ships |

## Armor

| Scenario | Offline | Shot step | Gap |
|---|---|---|---|
| Damage | `InventorySlots` (damage reaches the protection hook) | `63-equipment` (MP) | |
| Depletion | `InventorySlots` (worn condition kept) | `63-equipment` (MP, worn vest) | Armour worn down to zero is not checked by name |
| Unequip | `InventorySlots` | `63-equipment` (MP) | |
| Death | `InventorySlots` (keeps the armour left) | none | No shot after a death with armour on |
| Reconnect | none | `63-equipment` (MP) | No offline check of worn armour across a rejoin |

## Hotbars

| Scenario | Offline | Shot step | Gap |
|---|---|---|---|
| All thirty positions | `HotbarJourney` (3 bars by 10 slots) | `Input/journeys.ps1` shows cells | Shots do not walk all thirty |
| Alt switching | `HotbarJourney`, `HotbarKeys` | `Input/keys.ps1`, `walk.ps1` | |
| Zero | `HotbarJourney` (slot ten on 0) | none | No in-game press of 0 |
| Wheel | `HotbarWheel`, `HotbarJourney` | `Input/keys.ps1` | |
| Previous weapon | `UiHud` (returns to the weapon held before), `HotbarSwitch` (source check) | none | No in-game step for the previous-weapon key |

## Persistence

| Scenario | Offline | Shot step | Gap |
|---|---|---|---|
| Save | `InventoryJourney` (host saves the same layout) | `Scenarios/90-restart` (MP) | |
| Reconnect | `ItemDrops` (drop returned) | `94-returning` (MP, layout and selected bar) | Items and equipment were empty in the 22 Dec run |
| Restart | `ItemDrops` | `90-restart`, `94-returning` (MP) | Equipment after a restart is not covered |
| Different devices | `Gameplay/LayoutStoreChecks` (reads the source for the refusal only) | none | No behaviour test of two clients editing one account |
| Stale writes | same source check; `InventorySlots` (older slots) | none | No behaviour test that a stale layout write is refused |

## Gaps worth closing first

1. A behaviour test for a stale layout write ("Layout changed on another device"): offline, host code.
2. Worn armour across rejoin and restart: offline, plus one step in `94-returning`.
3. Inventory shots: empty, filtered, full, blocked Drop.
4. Armour appearance on the player: needs a shipped or test armour model first.
