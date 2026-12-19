# UI Commerce: editor evidence, 2026-12-18

Steam s&box 26.12.17 editor (`sbox-dev.exe -project darkrp_next.sbproj -mcp`), scene `minimal`, `rp_dev_session 1`, play mode.
Driven only through sbox-cli: `run_csharp` (open the rail page, synthetic panel clicks, in-process focus flag) and `camera_screenshot` with UI.
No mouse or keyboard input. All three pages fit without scrolling at 1600×900, so each top shot is also the bottom of the page.

| Shot | What it shows |
|---|---|
| 01-jobs-top | Jobs: salary in the header, search, six job cards (salary, slots, one-line description), Citizen marked Current, Apply on the rest. |
| 02-jobs-applied | After Apply on Medic: Medic is Current (1/4 slots) and first; header keeps the salary. |
| 03-shop-top | Shop: wallet, search, All / Featured, seven product tiles with name and price. |
| 04-shop-selected | Apple selected: the item card with what you own and Buy for $5. |
| 05-shop-quote | Server quote: Cancel / Confirm $5, quote countdown. |
| 06-shop-bought | Confirmed: "Bought Apple.", wallet $2,490, owned count refreshed. |
| 07-payments-top | Payments: recipient search and list, amount field with presets, Review payment. |
| 08-payments-filled | Test recipient selected, $50. |
| 09-payments-review | Server quote: recipient and amount, expiry, Cancel / Pay $50. |
| 10-payments-paid | Recent: Test recipient, $50, Paid; wallet $2,440. |

Fixed during this check (5e23833 → next commit): results were missed because the dev host answers inside the send call
(pages now record before sending); listing requests dropped by the host's 0.25 s pacing are retried; the Jobs header keeps
the salary while the host's salary notice catches up after a job change.

Seen but not UI Commerce's:
- After a job change in the dev session, `GameManager.LocalJobTitle` is null and `LocalHudEconomy` drops gross and interval
  (public job is correct). Server (dev session). Until the next title notice the rail card shows "Browse jobs → Check current job" (Client UI).
- The old private-replies tile ("Read when ready · 1 unread · Read replies P") pops up on top of the menu after every
  apply, purchase and payment, repeating what the page already shows (Client UI).

## Round two: the UI matrix, 2026-12-18 (snapshots 3e8c81e, then 8424499 for Shop)

Steam s&box 26.12.18 editor, launched only with `Tools/EditorSnapshot.ps1 -Role uicommerce -Launch` (minimised, never
focused: `Application.IsFocused` was false the whole turn). Driven only through sbox-cli: `run_csharp` opened pages with
`CityHelp.ShowPage`, clicked controls with synthetic `onclick` events, set sizes with `DrnViewportPreview.Set` and looks
with an unsaved settings draft; `camera_screenshot` 1600×900 with UI. No mouse or keyboard input. Real editor viewport
1566×845; every shot below is the 1920×1080 layout unless its name says otherwise (all s&box windows are 1080 units high,
so 1920×1080 also covers 1280×720). Nothing scrolls on any of the three pages, so every shot is also the page bottom.

"(forced)" means the state was set in memory on the open page because the dev session can't produce it; the page then
drew it with its own code. Search text was set on the page field (typing needs keys).

| Shot | What it shows |
|---|---|
| 11-jobs-full-1920x1080 | Security guard 1/1 with a Full badge (dev stand-in, e554d0c); Apply on open jobs. |
| 12-jobs-empty-search | Search "zzz": "No job matches". |
| 13-jobs-loading-forced | Loading state (forced). |
| 14-jobs-error-forced | "Jobs didn't load" with Retry (forced). Retry was clicked: the list reloaded. |
| 15-jobs-refusal-line-forced | A refusal replaces that job's fact line in red; nothing else moves (forced). |
| 16-jobs-applied-medic | Real Apply on Medic (addon job, no focus): Current, 1/4, header "Salary $220 every 5 min". |
| 20-shop-pick-an-item | DrnDetailSlot placeholder "Pick an item"; coloured DrnItemLook tiles with prices. |
| 21-shop-apple-chosen | Apple chosen: compact tile, facts, Buy for $5. Slot 88.2 units, same as the placeholder. |
| 22-shop-quote | Quote: "Quote held for 28 s" on the second line, Cancel / Confirm $5. Slot still 88.2; grid didn't move. |
| 23-shop-empty-search | Search "zzz": "Nothing matches". |
| 24-shop-loading-forced, 24b-shop-error-forced | Loading, and error with Retry (forced). Retry clicked: catalogue reloaded. |
| 25-shop-cancelled | Cancel clicked: back to Buy. |
| 26-shop-bought | Confirm clicked: "Bought Apple.", wallet $2,495. |
| 27-shop-quote-expired | Quote left 32 s: "That quote expired. Buy again for a new one." |
| 28-shop-cant-afford | `rp_dev_wallet 3`: every price red, Buy disabled, "Not enough money in your wallet." |
| 29-shop-refused-by-server | Client guard bypassed in memory; the host refused and ShopReviewRefused showed its reason at once. |
| 30-shop-prefilled-notebook | `CityGuide.TryOpenShopProduct("goods.notebook")` from a closed menu: Shop opens with Notebook chosen. |
| 41-pay-start | Payments: recipient list (Selectable rows), amount, chips, Review payment. |
| 31-pay-prefilled | `DrnPaymentsPage.PrefillRecipient` + ShowPage: Test recipient checked. |
| 32-pay-preset-50-selected | $50 chip clicked: selected chip, field 50. |
| 33-pay-over-wallet | 99999: field error "You have $2,500.", nothing sent. |
| 34-pay-review, 35-pay-review-cancelled | Review card; Cancel clicked: back to the form. |
| 36-pay-quote-expired | Quote left 32 s: "That quote expired. Review again." |
| 37-pay-refused-by-server | Client guard bypassed in memory; PaymentReviewRefused showed the host's reason at once. |
| 38-pay-paid | Pay $50 clicked: Recent row Paid, wallet $2,450. |
| 39-pay-unconfirmed-forced | No result in time: Unconfirmed badge (forced age). |
| 40-pay-no-recipients-forced | "No one else is online" (forced: the dev stand-in is always listed). |
| 5x-{jobs,shop,payments}-1024x768 | 4:3 layout (1440×1080 units). |
| 5x-{jobs,shop,payments}-2560x1080 | 21:9 layout. |
| 6x-{jobs,shop,payments}-dawn-130 | Golden Dawn palette, interface scale 130%. Shop slot 88.5 units. |
| 7x-{jobs,shop,payments}-high-contrast | Default palette, high contrast, 100%. |

Also checked: Server's 6feee11. Right after Apply, `LocalJobTitle` = "Medic" and `LocalHudEconomy` = ($2,500, $220, 300 s).

Fixed during this turn: **8424499**. Shop's separate status line collapsed when empty and added a line when set, so the
detail slot went 88 → 98 → 115 units and the grid moved on a pick and on a quote. The status now takes the item's second line.

Not seen:
- `CityGuide.TryOpenPaymentRecipient` returns false for the dev stand-in account (not an individual Steam account), so
  the API path needs a second real player; the page side of the handoff is seen in 31.
- (Seen in round 3, shot 91: the dev shop's goods.apple now shows "+15 Food · +5 Water".)
- Real keys (typing, Esc) and a second player.

Found and fixed after the turn (28a84a5; seen rendered in round 3, shots 92–96):
- Payments' Recent list belonged to the page instance, so closing and reopening the menu emptied it; it now lasts the client session.
- Shop kept the last status on the chosen item after Retry (e.g. a stale refusal reason); the player's Reload and Retry now clear it.
- Payments' amount error line appeared under the field and pushed the chips and button down; the field now always has a note
  ("Whole dollars, up to $2,500") that the error replaces.

## Round three, 2026-12-18 (snapshot 6b812fc)

Same method as round two (EditorSnapshot -Launch, pid 32904, never focused; sbox-cli only; 1600×900 camera shots of the
1920×1080 layout unless named). Checks Theme's DrnItemTile change 0acc5a7 and UI Commerce's 28a84a5 rendered.

| Shot | What it shows |
|---|---|
| 90-shop-tiles-icons | Tile glyphs at full size in the M menu (Theme 0acc5a7 overrides the shell's 21px rule). |
| 91-shop-apple-picked-check | Apple clicked: accent border plus a small check in the tile's top-right, nothing resized. Detail slot 88.2 units, grid at 465.2 as before. Restore line "+15 Food · +5 Water" now shows in the dev session (goods.apple). |
| 92-shop-stale-refusal-before-retry | Real host refusal at `rp_dev_wallet 3`, wallet then restored: the old reason still shows (the case 28a84a5 fixes). |
| 93-shop-reload-clears-status | Header Reload clicked: status cleared, facts back, slot still 88.2. |
| 94-pay-amount-note | Amount field note "Whole dollars, up to $2,500"; chips at y=570. |
| 95-pay-over-wallet-no-shift | 99999 + Review: "You have $2,500." replaces the note; chips still at y=570. |
| 96-pay-recent-after-reopen | Paid $50, closed the menu (CityHelp component gone), reopened Payments: Recent still shows Test recipient $50 Paid. |
| 97-shop-dawn-130-check | Golden Dawn, 130%: Bread picked, check mark and icons scale with the tile; "+25 Food". |
| 98-shop-coffee-stamina | Snapshot 7a88343 (Server 0279428 adds drn.coffee to the dev shop): Coffee picked, "+15 Water · +40 Stamina"; slot 88.2. |
| 99-shop-notebook-no-restore | Notebook picked: "$12 each · You own 1 of 3" and no restore line; slot 88.2. |
