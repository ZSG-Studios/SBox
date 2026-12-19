# UI Inventory shot list
Commit the code is at: HEAD (dev hotbar states and the hotbar equipped mark need the rp_dev_hotbar_state commit; also needs 3214ae1, 5c70a8a, 5e4d98b, f17f665, aac0fe1, c54d503, ab8a616, 14d0784 and 3070891, all on main)
UI-Matrix rows: "Inventory (equipment slots, items, details, three hotbars)" and "Hotbar editor (in Inventory)"

## Setup (once)
- console: `rp_dev_session 1`
- run_csharp to open the page: `DarkRPNext.Client.DrnMenu.ShowPage( "inventory" )` (CityHelp is now DrnMenuShell; DrnMenu is the public front door)`
- run_csharp helper to reach the page (every probe below uses it). Private members go through reflection:
  ```csharp
  var page = Game.ActiveScene.GetAllComponents<Sandbox.ScreenPanel>().SelectMany( s => s.GetPanel().Descendants ).OfType<DarkRPNext.Client.DrnInventoryPage>().First();
  object F( string n ) => page.GetType().GetField( n, BindingFlags.NonPublic | BindingFlags.Instance ).GetValue( page );
  void S( string n, object v ) => page.GetType().GetField( n, BindingFlags.NonPublic | BindingFlags.Instance ).SetValue( page, v );
  void Call( string n, params object[] a ) => page.GetType().GetMethod( n, BindingFlags.NonPublic | BindingFlags.Instance ).Invoke( page, a );
  DarkRPNext.Client.DrnInventoryPage.Cell Hot( int i ) => new( DarkRPNext.Client.DrnInventoryPage.Zone.Hotbar, null, i );
  DarkRPNext.Client.DrnInventoryPage.Cell Item( string id ) => new( DarkRPNext.Client.DrnInventoryPage.Zone.Item, id );
  ```
- Drags: the page's own drag code with the test seam, as in rounds 1–5. Set `pointerOverride` (a `Vector2?` screen point) to the source cell's centre, then `Call( "BeginDrag", cell )` with that `DrnDragCell`. Move `pointerOverride` to the target, `Call( "MoveGhost" )`, shoot mid-drag, then `Call( "EndDrag", true )`. Read the result back from `DrnLoadout.Layout.Encode()` / the equipment slots.
- Measurements: log `F( "hotbarCell" )`, `F( "tileSize" )` and `F( "equipCell" )` with each size shot (UI units).

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Inventory · populated top | open as above | Equipment is one centred row: Armor, plus Special when a mask is owned. No Primary, Secondary or Melee slot anywhere. Item tiles fill each grid row edge to edge (no gap on the right). The art is large, with no outline or halo. |
| 02 | Hotbars · three bars | scroll until the Hotbars card is in view | Ten cells per bar on one row. The cells share the card's full width with no empty space beside the rows. Each cell is square, about 87 units at 16:9 (`hotbarCell` ≥ 80 at 1920×1080). The bar buttons sit on the left. One muted key line under the bars reads "←/→ move · ↑ pick up · Delete clear" (or the player's own keys). |
| 03 | Inventory · scrolled to bottom | wheel the page body to the end | The last row and the pager (only if there is more than one page) are fully visible; nothing is clipped. |
| 04 | Item selected | `Call( "Select", Item( "goods.apple" ) )` | Accent border and check, same size as its neighbours. Details show Favorite, Drop, Discard and Check give. Drop appears only on droppable rows. |
| 05 | Hotbar cell selected | `Call( "Select", Hot( 0 ) )` | Accent border and check, no resize, no layout shift anywhere on the page. |
| 06 | Keyboard carry | `S( "selected", Hot( 0 ) ); S( "carry", 0 ); S( "selected", Hot( 3 ) ); page.StateHasChanged()` | Cell 0 faded (carried), cell 3 accent and glow (where it would land). The key line reads "… put it here · … cancel". |
| 07 | Keyboard put down | from 06: `Call( "SendLayout", "swap", 0, 3, "" ); S( "carry", -1 )` | Keys 1 and 4 swapped (read back). While the host answers, both cells are dimmed (pending). Restore afterwards with the same swap. |
| 08 | Hotbar states (U2-31, forced) | Put goods.apple on cells 1–4 (Add to hotbar), then `rp_dev_hotbar_state 2 warning`, `rp_dev_hotbar_state 3 blocked`, `rp_dev_hotbar_state 4 pending`; afterwards `rp_dev_hotbar_state all off` | Cell 1 plain (assigned), cell 2 "!" warning mark and still clickable (tooltip "· None left" or the stock hint), cell 3 no-entry mark (tooltip "· Restricted here"), cell 4 dimmed (tooltip "· Saving…"). Empty cells show only their quiet key number. All cells stay the same size. |
| 09 | Drag item → hotbar | drag goods.bread onto bar 1 cell 6 | Every valid hotbar cell glows during the drag; the Armor and Special slots dim. After the drop, cell 6 shows bread (read back). |
| 10 | Drag hotbar → hotbar | drag cell 6 onto cell 1 | Swapped (read back). |
| 11 | Drag hotbar off the bars | drag cell 1 onto the item grid | Cleared (read back). |
| 12 | Drag vest → Armor, then slot → grid | as in r3-12 | Armor glows during the drag. Equipped, then unequipped (both read back). |
| 13 | Drop zone during a drag | start dragging goods.apple and hold `pointerOverride` mid-page | A "Drop on the ground" tile shows at the bottom centre, highlighted. It appears only while a droppable item is dragged; drag the vest while equipped (not droppable) and it is absent. |
| 14 | Drop on the zone | move `pointerOverride` onto the zone, then `EndDrag( true )` | The line under the grid reads "Dropped N in front of you." The apple count drops (read back). Pick it up again with Use in a later step if you can. Otherwise mark the pickup not seen. |
| 15 | Drop button with amount | select goods.apple, press + twice, then press Drop | "Dropped 3 in front of you." The count goes down by 3. |
| 16 | Favorites tab, empty | click the Favorites tab | "No favorites yet" with the star icon and its one line. |
| 17 | Favorite then tab | select goods.apple, press Favorite, open the Favorites tab | "Added to Favorites." The tab lists only the apple. Unfavorite there removes it, and the empty state comes back. |
| 18 | Reset all confirm | press "Reset all" | It shows Cancel and a red "Reset all hotbars". Press Cancel, and the layout is unchanged (read back). |
| 19 | Clear bar confirm | press "Clear bar N" | Cancel and a red "Clear bar N"; Cancel keeps the layout. |
| 20 | Discard confirm | select goods.apple, press Discard | Theme DrnConfirmRow: "Discard 1 × Apple? This can't be undone." with Cancel. Press Cancel. |
| 21 | Loading (forced) | `rp_dev_inventory_state hold`, then press Reload | "Loading your items…" centred in the page; after about 6 s it turns into the error state below. |
| 22 | Error + Retry (forced) | `rp_dev_inventory_state fail`, press Reload; then `rp_dev_inventory_state ok` and click Retry | "Items unavailable · The server didn't answer." with Retry. Retry with ok reloads the items. |
| 23 | Empty inventory (forced) | `rp_dev_inventory_state empty` (restore with `ok`) | "Your inventory is empty · Items you buy in the Shop appear here." No pager. |
| 24 | Empty search | search "zzzz" | "No matching items" and its one line. |
| 25 | Protect, then Unprotect (U2-11) | select goods.bread, press Protect; then Unprotect | "Protected from discard for this session." The tile gets the lock mark, and Discard and Drop are hidden while it is protected. Unprotect brings them back. |
| 26 | Discard for real (U2-11) | select goods.apple, press Discard, then confirm "Discard 1" | "Discarded 1. You now hold N." The count goes down by 1 (read back). Dev items live in memory, so this is safe. |
| 27 | Inventory journey (U5-27) | one run: Consumables tab, select goods.bread, Add to hotbar, keyboard-carry it from bar 1 to bar 2 (shots 06–07 method), then clear it with HotbarClear state (or Remove from hotbar) | Each step reads back from the server. The bread quantity is the same at the end as at the start, because clearing never touches the item. |
| 28 | Job slot (U2-15, D-10) | buy "Test job badge" (dev.badge) in the dev Shop if the seed lacks it, then drag dev.badge onto the Job slot | The equipment row shows Armor, Special and Job, centred on one row. Job glows during the drag; equipped is read back. |
| 29 | Capacity (R-20) | populated page | The Items card subtitle reads "N items · M of 4,096 kinds", with M the host's used-stack count. After a Drop or Discard, M follows. There is no bar or invented limit. |
| 30 | Capacity near full and full (R-20, forced) | `rp_dev_inventory_capacity 3700`, then `4096`; restore with `-1` | "… · 3,700 of 4,096 kinds · nearly full", then "… · 4,096 of 4,096 kinds · full". One subtitle line, no wrap at 1024×768 and 130%. |
| 31 | Processing station, recipes (P-11) | Close the M menu; `rp_dev_process_screen` | Sheet titled "Workbench", "3 recipes". Each recipe card shows input tiles → output tile with amounts in the corner, the time, and Start. "dev.badge" reads "· for another job" with Start disabled and its tiles dimmed. Shoot at all three sizes and 130%; also scroll to the bottom. |
| 32 | Processing, no recipes | `rp_dev_process_screen empty` | Empty state "No recipes here", Close still works. |
| 33 | Processing, starting | Shot 31, click Start on the first recipe | Start reads "Starting…" and every Start is disabled. After 8 s with no answer: red line "The server didn't answer. Try again." (until Server v2's dev stand-in lands). |
| 34 | Processing, running | Shot 31, then `rp_dev_process_reply started dev.feast` | "Making 4 × Bread" card on top with "1 min 15 s left", output tile, progress bar filling, Cancel (red). All Start buttons disabled. |
| 35 | Processing, finished | Shot 34, then `rp_dev_process_reply finished` | Running card gone; green line "Made 4 × Bread." |
| 36 | Processing, refunded | Shot 34 again, then `rp_dev_process_reply refunded Interrupted` (and `refunded` for Cancelled) | Amber "Stopped: you left the station. Your items are back." / neutral "Cancelled. Your items are back." |
| 37 | Processing, refused | Shot 31, click Start, then within 8 s `rp_dev_process_reply refused MissingInputs` (repeat with WrongJob, Busy, WrongStation, Disabled) | Red line with the reason's English text; Start enabled again. |
| 38 | Processing, real dev path (Server fcef4b0b, df33bd9d) | stand by the workbench placed in front of you (or `rp_dev_station`), then `rp_dev_process_screen real` (stands in for Use; seed 2 goods.apple + 1 goods.water_large if missing) | "Workbench" with dev.apple_juice (anyone, 10 s), dev.bread_basket and dev.field_kit reading "5 s · For Medic". Start dev.apple_juice: running card about 10 s, then green "Made Coffee." (or the name the item has) and one fewer apple pair in Inventory. |
| 39 | Processing, real WrongJob and MissingInputs | Shot 38: Start dev.field_kit as Citizen; then Start dev.bread_basket | Red "This recipe is for another job." then "You don't have everything this recipe needs." |
| 40 | Processing, real Cancel | Shot 38: Start dev.apple_juice, then Cancel within 8 s | "Cancelled. Your items are back."; the apples are back in Inventory. |
| 41 | Hotbar equipped mark (U2-31) | equip dev.vest on Armor (shot 12), then Add to hotbar on dev.vest | That hotbar cell shows Theme's equipped mark; unequip and the mark goes. |
| 42 | Special slot (D-10, U2-15) | own dev.mask (dev Shop if the seed lacks it), drag it onto Special | Equipment row reads Armor, Special (mask equipped), plus Job when dev.badge is owned (shot 28). Without mask or badge, only Armor shows. |
| 43 | Reset all for real (U2-30) | press "Reset all", then the red "Reset all hotbars" | Every cell on all three bars is empty (read back `DrnLayout.Encode()`); items in the grid unchanged (ownership untouched). Dev layout is in memory, so a new dev session restores it. |
| 44 | Clear one bar for real (U2-30) | bar 2 selected, press "Clear bar 2", then the red "Clear bar 2" | Only bar 2 empties; bars 1 and 3 unchanged (read back). |
| 45 | Use from details (U2-10) | select goods.apple, press Use | The meal review opens (Use is offered only for usable items); Cancel returns to the page with the count unchanged. |

Every shot: 1920×1080, 1024×768 and 2560×1080; scale 130%; Gray or Golden Dawn; high contrast.
- Shots 02 and 05 matter most at 1024×768 + 130%. There the hotbar cells may fall below 80 units and switch to Theme's Compact marks (or Mini below 54). All ten cells must still fit on one row without clipping.
- Shots 06–20 need only 1920×1080 in the default theme, plus one 130% shot of 02, 13 and 16.

## Buttons to click (through their handlers)
- Processing screen: Start, Cancel, Close (shots 31–37).
- Favorite, Unfavorite, Drop, Discard → Cancel, Use (goods.apple), Add to hotbar, Remove from hotbar, Equip, Unequip, Check give, Clear bar → Cancel, Reset all → Cancel, bar buttons 1/2/3, the sort button, every tab (including Favorites), Reload, Retry, and the pager (only if more than one page).

## Not seen here (needs real keys, focus or a second player)
- Keyboard focus ring on tiles (U2-07): needs the user (real Tab key, window focus).
- Keyboard keys pressed for real (←/→, ↑, ↓ and Delete through `DrnControls.Pressed`). Shots 06–07 set the state directly. Settings v2 wants to know whether the "DEL" key name fires.
- A real-mouse drag, a release truly off the page (over the rail), and edge scroll while dragging.
- Picking a dropped item back up with Use. Server-refused drops (TooMany, NoRoom), unless you can force them.
- (Job slot is now reachable: shot 28, dev.badge from Server 10e5729.)
- Give to a second player.
- Processing opened by a real Use key press (shot 38 sends the same request), and walking away while it runs (Interrupted refund) with real movement.
