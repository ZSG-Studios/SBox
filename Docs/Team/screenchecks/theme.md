# Theme shot list
Commit the code is at: HEAD (Theme 5446169 §5 components, 101b606 pager unknown-total mode, 7db8caf DrnTextArea, DrnColorPicker, DrnTooltip, popup keyboard/pad navigation)
UI-Matrix rows: none yet. The gallery is a developer screen; these shots are evidence for Status rows U1-28 (component library), R-22 (tooltip, colour picker) and R-23 (this list), and for the shared pieces every page uses.

The gallery (`DrnThemeGallery`, a PanelComponent) is not mounted in any scene. Shots mount it on its own ScreenPanel with the probe below and remove it after. Popups (select menu, context menu, confirm dialog) are opened from code, the same calls the controls make on click.

## Setup (once)
- console: `rp_dev_session 1`, press Play, wait for the player to spawn.
- run_csharp (mount the gallery):
  ```csharp
  var go = new GameObject( true, "drn-theme-gallery" );
  var sp = go.Components.Create<Sandbox.ScreenPanel>(); sp.ZIndex = 400;
  go.Components.Create<DarkRPNext.Client.DrnThemeGallery>();
  ```
  Remove: `Game.ActiveScene.GetAllObjects( true ).Where( g => g.Name == "drn-theme-gallery" ).ToList().ForEach( g => g.Destroy() );`
- Helper used below (find a panel in the gallery):
  ```csharp
  Sandbox.UI.Panel G() => Game.ActiveScene.GetAllObjects( true ).First( g => g.Name == "drn-theme-gallery" ).Components.Get<Sandbox.ScreenPanel>().GetPanel();
  ```
- Scroll the gallery to a card: `var c = G().Descendants.OfType<DarkRPNext.Client.DrnCard>().First( x => x.Title == "<card title>" ); c.ScrollIntoView();` (or set the scrolling parent's `ScrollOffset`).
- Looks (editor only, nothing saved): `rp_dev_look gray 130 0`, `rp_dev_look dawn 100 0`, `rp_dev_look default 100 1` (high contrast), `rp_dev_look default 100 0 1` (compact layout), `rp_dev_look reset`. Arguments: palette default|gray|dawn, scale 90|100|115|130, contrast 0|1, compact 0|1. The log line confirms the look; record it with each shot. Scale applies to menus when they next open, so close and reopen the M menu after changing it (the gallery picks it up at once). Opening Settings ends the preview; run the command again after.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Gallery · top | mounted, scroll 0 | Header "Theme components" with subtitle; Buttons, Fields and Item tiles cards; all colours from the palette (no white or black boxes); even gaps between cards |
| 02 | Item tiles | scroll to "Item tiles" | Square boxes, icon centred and filling most of the box with no outline or halo; amount bottom-right, hidden at 1; name below; one state mark top-right; selected tile the same size as the others |
| 03 | Page blocks | scroll to "Page blocks" | Split layout: list left, side panel right, both top-aligned; selected row shows the accent border and a right-side mark, same height as its neighbours; identity block (round avatar, name, meta line); status dots and colour swatches in one row; the key chip; the setting note with its tag; action buttons right-aligned |
| 04 | Controls · closed | scroll to "Controls" | Toggle "Show names" on (knob right, accent track); "Owner only" toggle dimmed; select shows "General" with a chevron, as tall as a button; "Alex Mercer" row; pager "1–24 of 130" with Prev disabled; "Discard" and "Sell house" buttons |
| 05 | Controls · toggle off | run_csharp: `G().Descendants.OfType<DarkRPNext.Client.DrnToggle>().First().Changed?.Invoke( false )` | Knob moves left, track turns neutral; row height unchanged |
| 06 | Controls · select open | run_csharp: `var s = G().Descendants.OfType<DarkRPNext.Client.DrnSelect>().First(); var m = DarkRPNext.Client.DrnMenuPopup.Open( s ); m.AddItem( "General", "storefront", () => {}, selected: true ); m.AddItem( "Gun", "local_police", () => {} ); m.AddItem( "Car", "directions_car", () => {}, disabled: true );` | Menu sits directly under the select, at least as wide, above every other panel; "General" shows a check at the right without growing; "Car" dimmed. At 1024×768 with the select near the bottom it opens upward instead of off-screen |
| 07 | Controls · context menu | run_csharp: `var r = G().Descendants.OfType<DarkRPNext.Client.DrnListRow>().First( x => x.Title == "Alex Mercer" ); var m = DarkRPNext.Client.DrnMenuPopup.Open( r ); m.AddHeading( "Alex Mercer" ); m.AddItem( "Send message", "mail", () => {} ); m.AddDivider(); m.AddItem( "Kick from party", "person_remove", () => {}, danger: true );` | Heading, two items, a divider; danger item in the danger colour; shadowed card, no hand-made border |
| 08 | Controls · pager page 2 | run_csharp: `G().Descendants.OfType<DarkRPNext.Client.DrnPager>().First().Changed?.Invoke( 24 )` | Caption "25–48 of 130"; Prev and Next both enabled; pager width unchanged |
| 09 | Controls · confirm row | click "Discard" (run_csharp: find the DrnButton with Text "Discard" and call `Pressed()`) | The two buttons are replaced in place by "Discard 3 Medkits? This can't be undone." with Cancel and a red Discard; card height grows by one row at most |
| 10 | Controls · confirm dialog | run_csharp: `var b = G().Descendants.OfType<DarkRPNext.Client.DrnButton>().First( x => x.Text == "Sell house" ); DarkRPNext.Client.DrnConfirm.Open( b, "Sell this house?", "You get $12,500. Your keys stop working at once.", "Sell", () => {} );` | Dim scrim over the whole screen; dialog centred; title, detail, Cancel and red "Sell"; Cancel highlighted (destructive default). Remove: `Game.ActiveScene.GetAllComponents<Sandbox.ScreenPanel>().SelectMany( s => s.GetPanel().Descendants ).OfType<DarkRPNext.Client.DrnConfirm>().ToList().ForEach( d => d.Close() );` |
| 11 | Text and colour · empty | scroll to "Text, colour and tooltips" | Text area labelled "Announcement" with the placeholder, three-plus lines tall, hint under it, "0 / 280" at the right of the foot; 12 swatches in a wrapping grid, the blue one with a check; hex field "#1E88E5" with a preview chip |
| 12 | Text and colour · filled | run_csharp: set the DrnTextArea's `Value` to a 300-character text (`new string( 'a', 60 ) + " " ...` five words) and call `StateHasChanged()`; set the DrnColorPicker's `Value = "#F4B400"` | Text wraps inside the box and scrolls, never widens the card; counter reads "n / 280" and turns to the error colour past 280 (report what it shows); the yellow swatch shows the check in a dark ink, the blue loses it; no swatch changes size |
| 13 | Text and colour · bad hex | run_csharp: type `#12` into the colour picker's hex DrnField (`Value = "#12"`) | Field shows its error line; the selected swatch and preview keep the last good colour |
| 14 | Page block | scroll to "Page" | Two DrnPage examples side by side: "Shop" with pinned toolbar, category cards, list with one selected row; "Property" in error state with a centred message and Retry |
| 15 | Gallery · bottom | scroll to the end | Jobs card, Empty state card fully visible, bottom padding equal to the top; nothing clipped |
| 16 | Item tiles · weapon art (D-08, U2-06) | scroll to "Item tiles", third row | Solid weapon renders (M4, MP5, crowbar, physics gun) centred, filling most of the box, no outline, halo or line-art tint; amount, marker and lock mark in their corners; the compact and mini tiles keep the same art scale. Same on Gray and high contrast |
| 17 | Selection never resizes (D-32) | run_csharp: `string S( Sandbox.UI.Panel p ) => $"{p.Box.Rect.Width:0}x{p.Box.Rect.Height:0}"; foreach ( var t in G().Descendants.OfType<DarkRPNext.Client.DrnItemTile>() ) Log.Info( $"tile {t.Name} compact={t.Compact} mini={t.Mini} selected={t.Selected} {S( t )}" ); foreach ( var r in G().Descendants.OfType<DarkRPNext.Client.DrnListRow>() ) Log.Info( $"row {r.Title} selected={r.Selected} {S( r )}" );` | Log: every tile of one kind (normal, compact, mini) has the same size whether selected or not; rows in one list share a height whether selected or not. Shot of the Page blocks list (03) and the tile rows: selection is the accent border plus a right-side or top-right check only, no "Selected" badge |
| 18 | Escape closes only the top popup (U6-15) | console `rp_help` (M menu open); run_csharp: `var m = DarkRPNext.Client.DrnMenu.OpenPanel( Game.ActiveScene ); DarkRPNext.Client.DrnConfirm.Open( m, "Leave the job?", "You lose your job items.", "Leave", () => {} );` shot; then run_csharp `Input.EscapePressed = true;` and shot again after a frame | First shot: dialog over the menu with the scrim. Second: the dialog is gone and the M menu is still open. If the synthetic Escape does nothing (engine resets it before the ticks), mark "not seen: needs the user" and keep the first shot |
| 19 | Looks (U1-25, U6-16) | 01, 04 and 11 with each of `rp_dev_look gray 100 0`, `rp_dev_look dawn 100 0`, `rp_dev_look default 100 1` | Charcoal default; on Gray and Dawn all text stays readable (muted text clearly lighter or darker than its card), accent and status colours distinct; high contrast adds card outlines. No white or black boxes, no unthemed controls |

Sizes and looks: 01, 03, 04, 06, 10, 11, 15 and 16 at all three sizes (1920×1080, 1024×768, 2560×1080), 130%, Gray or Golden Dawn, and high contrast. The others at 1920×1080 default and 1024×768. 130% shots with `camera_screenshot` (`ui_screenshot` crops scaled content).

## Status rows these shots cover
| Row | Shots |
|---|---|
| R-22 (tooltip, colour picker) | 11, 12, 13 (tooltips: not seen, mouse) |
| R-23 (this list) | all |
| U1-25 (design language) | 01, 19 |
| U1-26 (tokens, no magic px) | 01–16 at every size: spacing even, nothing clipped |
| U1-27 (one font, clear type, no clipping) | 01, 03, 11, 14, 15 at 1024×768 and 130%: no clipped labels; one family throughout |
| U1-28 (component library) | 04–13 |
| U2-06, D-08 (item tiles, art) | 02, 16; the pages themselves are in ui-inventory.md, ui-commerce.md, hud.md |
| D-32 (selection never resizes) | 03, 17 |
| U6-15 (Escape order, nested dialogs) | 10, 18 |
| U6-16 (readable palettes, responsive) | 19 and the full size set |
| U5-07 (shared foundation) | 01, 14; Home and Inventory shots are in ui-home.md and ui-inventory.md |

## Buttons to click (through their handlers)
- Toggle `Changed` (05), pager `Changed` (08), "Discard" `Pressed` then the confirm row's Cancel and Discard (`Cancelled`/`Confirmed`, both return to 04's buttons), "Sell house" via `DrnConfirm.Open` (10), dialog Cancel (its button's `Pressed` closes the dialog), menu items in 06/07 (`Pressed` closes the menu).
- Disabled "Owner only" toggle and disabled "Car" item must not react.

## Not seen here (needs real keys, focus, or the mouse)
- Tooltips: they show on mouse hover only ("info" button: plain text; "Locked": title plus detail, themed card). Needs the mouse; Coordinator's local run.
- Right-click on "Alex Mercer" opening the menu at the cursor (the `onrightclick` event name is unverified).
- Keyboard and pad navigation in the menu and dialog (arrows/slot keys move the highlight, Enter/Use picks, Escape/pad Reload closes; Escape is consumed so the M menu does not also close).
- Typing in the text area and hex field; clicking outside a popup to close it.
- Popup layering over the open Q menu (UI Spawn's screen) and over the M menu.
