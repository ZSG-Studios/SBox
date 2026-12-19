# Client UI shot list
Commit the code is at: HEAD (Client UI 78d968b5 and later: the shell is DrnMenuShell, opened through DrnMenu)
UI-Matrix rows: `M-menu shell and rail`, `Shell page routing (D-47)`, `Settings · Appearance`, `Settings · HUD`, `Settings · Crosshair`, `Settings · Hotbar`,
`Settings · Notifications`, `Settings · Controls`, `Private replies (expanded reader)`

The M menu is `DrnMenuShell` (Code/Roleplay/Client); drive it through the static `DarkRPNext.Client.DrnMenu`. Open it and switch pages from `run_csharp`; nothing here needs a key press.
Settings has five tabs (DrnTabs at the top of the Settings page); click a tab by sending `onclick` to it, as in the earlier
client shots (Docs/Team/evidence/client/README.md).

## Setup (once)
- console: `rp_dev_session 1`, `rp_dev_party member 1` (so the Party page has content). Services states: `rp_dev_services <driver|mechanic|courier|busy|empty|npcs> <0|1>` (Services owns those shots; 04 needs only the default)
- run_csharp, open the menu on a page: `DarkRPNext.Client.DrnMenu.ShowPage( "settings" );` (if it returns false the menu is
  closed: `DarkRPNext.Client.DrnMenu.TryOpenPage( "settings" );` then wait two frames). Same for any rail id: home, inventory,
  jobs, shop, property, garage, city, payments, reports, character, party, business, services, help, settings.
- run_csharp, show the private replies reader (dev session lets the editor host stand in for a client):
  `var m = DarkRPNext.GameManager.Current; var id = Sandbox.Connection.Local.Id; DarkRPNext.Client.PrivateReplies v = null;`
  `for ( var i = 0; i < N; i++ ) v = DarkRPNext.Client.PrivateReplies.Deliver( v, m, id, $"Staff reply {i + 1}: sample text.", i % 3 == 2 );`
  then `DarkRPNext.Client.PrivateReplies.OpenFromMenu( Sandbox.Game.ActiveScene );` (N = 1 for "one", 12 for "many").
- Afterwards: close the menu (`DarkRPNext.Client.DrnMenu.Toggle()`), `rp_dev_party member 0`.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Shell · rail with Party, Business, Services | `ShowPage( "home" )` | Rail: Home, Inventory … Character, then **Messages** (mail icon; accent unread badge at the right when DrnComms.Unread > 0), **Party** (group icon), **Business**, **Services** (taxi icon), Help, Settings, Close. One column, same gaps, labels not cut. Home page beside it. |
| 02b | Shell · Messages page | `ShowPage( "messages" )` | Messages entry marked; Communication's DrnMessagesPage, one header. Badge text never pushes the label out of the rail. |
| 02 | Shell · Party page | `ShowPage( "party" )` | Party entry marked (primary); Parties' DrnPartyPage in the shell, one header. |
| 03 | Shell · Business page | `ShowPage( "business" )` | Business entry marked; UI Commerce's page, one header. |
| 04 | Shell · Services page | `ShowPage( "services" )` | Services entry marked; four cards Taxi, Garage, Courier, Places; header button "Work for a company". Click it → the shell moves to Jobs. |
| 05 | Settings · Appearance | `ShowPage( "settings" )`, tab Appearance | One header with Discard / Apply (disabled until a change), Undo / Reset in the toolbar; on/off rows are **switches** (DrnToggle), few-choice rows are **chips**, long lists a **dropdown** (e47c8e1). Rows line up in one column; nothing old below the last card. |
| 06 | Settings · Appearance · edited | flip any switch | Apply and Discard enable; the switch moves without the row changing size. Click Discard → back to 05. |
| 07 | Settings · Appearance · bottom | scroll the page body to the end with wheel events (`OnMouseWheel`) | Last row fully drawn above the page end space. Scripted ScrollOffset does not redraw: if not wheel, mark "needs wheel". |
| 08 | Settings · HUD | tab HUD | HUD switches as in 05; Crosshair section below: DarkRP Next dot / weapon reticle / none with check mark at the right and a preview. |
| 09 | Settings · Crosshair · each style | click weapon reticle, then none, then DarkRP Next dot; click a colour swatch | Colour row is Theme's DrnColorPicker with 7 named swatches (aef6810), disabled while style is none. Selected option keeps its size, check mark moves; colour, size and opacity controls show only when they apply; preview follows. Discard after. |
| 10 | Settings · Hotbar | tab Hotbar | Same row style as 05. |
| 11 | Settings · Notifications | tab Notifications | Same row style as 05. |
| 12 | Settings · Controls · populated | tab Controls | Cards in order Menus, Messages, Hotbars, Building, World, Driving, Movement, Combat, …, Other last. Menus holds M menu, second menu key, Inventory, Scoreboard, Emotes, **Party** (Off); Messages holds private replies keys and Accept/Decline care offer; Hotbars includes Hotbar clear slot (Delete). Engine keys (Movement, Combat, …) are rows like the rest. Each row: label, key chip, Off, reset. |
| 13 | Settings · Controls · capture | click the key chip of Inventory | The chip shows the capture state and the line "Press the new key. Escape cancels."; no other row changes size. Then `DarkRPNext.Client.DrnKeyCapture.Cancel()`. |
| 14 | Settings · Controls · conflict | run_csharp: set the Party key to I (same as Emotes) through the draft, or click Party's chip and send a key event "i" to it | Both rows show the conflict mark/text; Apply disabled or warns. Discard after. |
| 15 | Settings · Controls · Off / reset per key | click Off on Emotes, then its reset | Off reads "Off"; reset restores I; Apply/Discard follow. Discard after. |
| 16 | Settings · Controls · bottom | scroll to the end with wheel events | Last card (Other) fully drawn. "needs wheel" otherwise. |
| 17 | Private replies · one | probe with N = 1 | Reader window on Theme (drn-surface): title, one reply card, Back button, nothing on inline colours. |
| 18 | Private replies · many | probe with N = 12 | Filter chips at the top (selected chip accent, no resize), list scrolls, receipts (every third) show the receipt card. |
| 19 | Private replies · filter with no match | click a filter chip that has no rows | Empty card with the reset button (primary). Click it → all rows again. |
| 20 | Home · unread replies row | after 18, `ShowPage( "home" )` | UI Home's unread count reads 12 (or the unread number) and its Open button opens the reader (UnreadCount / OpenFromMenu, 57dbf63). |
| 21 | Rail · addon entries | `rp_dev_addon_tab on`, then open M | "Sample addon" (extension icon) and "Broken addon" sit after the built-in entries, before Help and Settings; same size as other entries. |
| 22 | Addon page | click "Sample addon" | DrnPage with the title "Sample addon" and the two sample lines in the body, on Theme, nothing clipped. |
| 23 | Addon page · error | click "Broken addon" | Error state "This addon page couldn't load." with Retry; Retry keeps the error (the sample always throws). `rp_dev_addon_tab off` while open → back to Home, both entries gone. |
| 24 | Every rail id renders its page (D-47) | for each id in `DarkRPNext.Client.DrnMenu.PageIds` (inventory, jobs, shop, property, garage, city, payments, reports, character, messages, party, business, services, help, settings; Home is `DrnMenu.Toggle()` from closed): `DrnMenu.ShowPage( id )`, wait two frames, shoot | That rail entry is marked; the body is that owner's Drn*Page (one header from DrnPage) or the placeholder card, never an old guide body or text block; no page shows another's body. 1920×1080 only. |

Shoot 01, 05, 08, 12 and 18 at every size and look (1920×1080, 1024×768, 2560×1080, 130%, Gray or Golden Dawn, high
contrast). The rest at 1920×1080 and one other size is enough: they change state, not layout.

## Buttons to click (through their handlers)
- Every rail entry once (including Messages, Party, Business, Services, plus the two addon entries after 21; Retry on 23); Close.
- Services' "Work for a company".
- Settings: each tab, Apply (after a change), Discard, Undo, Reset (then Discard/Undo to leave nothing saved), each crosshair option.
- Controls: a key chip (capture), Off, reset per key, Reset all (then Discard).
- Private replies: Back, a filter chip, the filter reset, Clear, copy.

## Not seen here (needs real keys, focus or a second player)
- Pressing a real key during capture, including Delete/Backspace binding and a lone Shift/Ctrl/Alt bound on release (Settings: Alt may go to the Windows menu bar).
- The M, Inventory, Party and Messages keys opening the menu (GuideShortcut, f07e352, 0e17f12).
- Escape inside an open DrnSelect or confirm popup closes only the popup, not the M menu (Theme 7db8caf).
- A private reply sent by real staff from a second player.
