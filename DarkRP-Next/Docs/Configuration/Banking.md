# Banking: cash, bank, ATMs and dropped cash

Banking role. Code in [Modules/Banking](../../Code/Roleplay/Modules/Banking). The setting keys are in the [settings README](README.md#bank-and-atms). This page says how they behave in play.

## Two balances

- **Cash** is what a player carries. It drops when they are killed, and they can hand it to someone nearby.
- **Bank** is safe. Salary, payments and transfers use it, and it never drops.
- **Existing balances become bank money.** Before this change every profile had one balance. That balance is now the bank balance, and cash starts at 0. Nothing is rewritten on disk, so the change cannot lose or duplicate money, and switching `Modules.Bank` off and on again is safe.
- **New players** start with `StartingBalance` in the bank and `StartingCash` in cash.
- **`Modules.Bank` off** gives one balance, as before. ATMs refuse deposits and withdrawals, nothing drops on death, and the HUD shows the single balance.

| Money movement | Cash | Bank |
|---|---|---|
| Salary | — | + |
| Shop purchase | Pays first, as much as the player carries | Pays the rest |
| Payment or tip to a player (`rp_pay`, Payments page, ATM transfer) | — | − sender, + recipient |
| ATM deposit | − amount | + amount − deposit fee |
| ATM withdrawal | + amount | − amount − withdrawal fee |
| Give cash (`rp_givecash <amount>`) | − giver, + receiver | — |
| Killed | − `CashDropOnDeathPercent` of cash | — |
| Picking up dropped cash | + the pickup's amount | — |

## ATMs

- The host places one ATM for each site in the map's `Atms` list, or the built-in list for the map when the map file has none. A settings reload moves them straight away. ATMs are networked objects that the server owns. Players cannot pick up, move or remove them.
- A player presses **Use** on an ATM to open the ATM screen. The screen offers deposit, withdraw, transfer to a player and the last 10 movements.
- Every request is checked on the server:
  - the player is alive and within `AtmUseDistance` of that ATM;
  - the amount is a whole number above 0 and within `BankMaxPerTransaction`;
  - withdrawals plus transfers sent today (UTC) stay within `BankDailyLimit`. A withdrawal counts without its fee; a transfer counts with its fee;
  - the balance covers the amount and any fee.

  A refused request changes nothing. The player sees a short reason, such as "Move closer to the ATM." or "That's above today's withdrawal and transfer limit."
- **Fees** are whole percents, rounded down. A deposit fee comes out of the deposit. A withdrawal fee is charged to the bank on top of the amount. A transfer fee (`BankTransferFeePercent`) is paid by the sender on top of the amount; the receiver gets the full amount. ATM deposit and withdrawal fees go to the city treasury (Business ledger kind Fee), once each: the credit carries a receipt derived from the operation, so a retry never credits twice. If the treasury can't take it right away (business book not loaded, or a storage error), the credit waits and is retried every 5 seconds; the log shows `treasury fee … waits for a retry`. A fee still waiting when the host stops stays charged to the player but never reaches the treasury, and the log line keeps its receipt. Transfer fees go to the treasury the same way once Server routes them; until then they leave the economy.
- **Transfers** use the same quote and confirm step as `rp_pay`. Nothing moves until the player confirms the quote, within 30 seconds. Every bank transfer, at an ATM or from the Payments page or `rp_pay`, follows the same per-transaction cap, daily limit and fee. If the fee setting changes between quote and confirm, the confirm is refused and the player asks again.

### ATM sites: format

ATM sites belong to one map, so they go in that map's file, `darkrp/maps/<map>.json`, never in `settings.json` (refused there). Example for `darkrp/maps/thieves.rpdowntown3t.json`:

```json
{
  "Atms": [
    { "Position": [ -3000, 1150, 0 ], "Yaw": 180, "Label": "Main Street" },
    { "Position": [ 1420, 1640, 0 ], "Yaw": 90, "Label": "Market Row" },
    { "Position": [ -1600, 180, 32 ], "Yaw": 0 }
  ]
}
```

| Field | Required | Rule |
|---|---|---|
| `Position` | yes | `[x, y, z]` in world units, each a finite number from -1000000 to 1000000. The ATM's origin: on the floor, at the back-centre of the machine. |
| `Yaw` | no (0) | Degrees, -360 to 360. The direction the screen faces, toward the player. `0` faces +X, `90` faces +Y. |
| `Label` | no | Shown on the ATM screen and the Use hint. At most 32 characters after trimming, no control characters. Empty or `null` means "ATM". |

- **Lists:** at most 32 ATMs per map. Unknown fields are refused, and a refused file keeps the last good settings.
- **Which list applies:**
  - a map file with an `Atms` list uses exactly that list;
  - `"Atms": []` means no ATMs on that map;
  - a map file without `Atms` uses the built-in list for the map, if there is one.
- **Applying changes:** check with `rp_settings_preview`, apply with `rp_settings_reload`. The ATMs move at once, and `rp_settings_doctor bank` shows how many are placed.

### ATM sites: placing one

- **Finding a spot:** stand where the ATM should go and read your position with `getpos`. Use the floor height from a trace or `getpos`, not a guess.
- **Against a wall:** put `Position` 12–14 units out from the wall face, so the back of the machine doesn't clip into it. Set `Yaw` to the wall's outward direction, into the street.
- **Clearance:**
  - the floor in front is level and clear for at least 48 units straight out, so a player can stand there;
  - players use an ATM from up to `AtmUseDistance` (default 96) and need line of sight to its screen;
  - the machine is about 28 units wide: keep it at least 64 units from any door edge or door swing;
  - leave at least 96 units of pavement free;
  - no slopes or steps.
- **The bank teller** is an NPC with an ATM desk 32 units in front of it, placed by Places & NPCs ([Places.md](../Places.md)), not by this list.

### Built-in sites for `thieves.rpdowntown3t`

None are listed yet. Downtown is surveying them in the editor with the rules above. Each passing site is an `AtmSite( Position, Yaw, Label )` in `AtmDefaults` (`Configuration/RpSettings.Bank.Server.cs`, Settings), the same three fields as the JSON. Until they ship, list your own in the map file as shown above.

## Giving cash

`rp_givecash <amount>` gives carried cash to the player you are looking at. That player must be alive, have a ready profile and be within `GiveCashDistance` (default 128 units). Both players see a short message. The move is one all-or-nothing journal entry.

## Donations

`rp_donate <city|business id|player> <amount> [cash|bank]` donates to the city treasury (`city`), to a business's account (its id), or to the player you are looking at (`player`). It takes carried cash first when that covers the whole amount, else the bank; add `cash` or `bank` to use only that one. A player gets carried cash only, exactly as with give cash above, including its range and checks; to pay a player from the bank, use a transfer. A donation has no fee and doesn't count toward `BankDailyLimit`, but it keeps the `BankMaxPerTransaction` cap and the usual request pacing. The business must exist and be open. The donor's money and the business or treasury account move in one all-or-nothing Business ledger entry of kind Donation, shown as "Paid a business or the city" in the donor's activity. A request sent twice is one donation to a business or the city.

## Charges from other features

Other features can charge a player a city fee through Banking, for example a prop spawn cost set by Protection. The charge takes carried cash when that covers the whole amount, otherwise the bank, and goes to the city treasury as a Fee entry in the Business ledger. It's all or nothing, and each charge has a receipt, so the same charge is never taken twice. A player who can't cover it is refused and nothing is taken. The feature that charges sets the amount and decides what happens on a refusal.

## Cash dropped on death

- When a player is killed, `CashDropOnDeathPercent` of their carried cash (default 100%, rounded down) leaves their account. It lands as a cash pickup where they fell. Bank money never drops. A player with no cash drops nothing.
- Anyone, including the player who dropped it, presses Use on the pickup to collect it. They must be alive and within 128 units. The server claims the pickup before it writes, so it is credited exactly once, even when two players press at the same moment.
- Pickups never hurt or push players, because players pass through them. Physics Safety's pickup rules in [PhysicsSafety.md](PhysicsSafety.md) apply:
  - `PickupLifetime`: an unclaimed pickup despawns after this long, and its cash is gone, as in classic city roleplay;
  - `PickupMergeRadius`: pickups that land close together merge into one with the summed amount;
  - the area and server caps.
- **If storage fails mid-write.** A death drop or a pickup write can fail in a way that leaves it unclear whether it was saved. The player is disconnected so their profile reloads from disk, and the server keeps that write waiting:
  - a death drop stays hidden; a pickup stays claimed, so nobody else can collect it;
  - when the player is back with a ready profile, the server sends the same write again with the same receipt. If the first write was saved, the journal recognises it and nothing is added twice; otherwise it is saved now (or refused if it no longer fits);
  - then the drop is shown (or removed after a pickup), or undone: no drop when the cash never left, the drop back when the pickup was never credited.

  The cash is never duplicated. Waiting writes are also saved in the server's data folder (`drn_bank_pending/`, one small file each), so they survive a restart and are retried whenever the player next joins. After a restart the drop itself is gone, so a saved death drop is put back on the ground, and an unsaved pickup's cash too. Each write is marked resolved on disk before its drop is shown or removed. Cash is lost only in two rare cases:
  - the server stops between that mark and the drop appearing;
  - the waiting write itself could not be saved (the log says "kept in memory only") and the server restarts before the player returns.

  The server log records each step with `[drn.bank]`. The files are tiny and never deleted, like the journals; leave them in place.
- Each drop, merge, despawn and pickup is written to the server log with the prefix `[drn.bank]`, and so is a drop removed any other way with its cash unclaimed (an admin's remover, a cleanup, a map change). The account rows are in the profile journal.

## Logs and checks

- `rp_settings_doctor bank` prints the active bank rules and the number of ATMs on this map.
- Server log lines start with `[drn.bank]`: deposits, withdrawals, gifts, drops, merges, despawns, pickups and ATM placement.
- Editor dev session only (`rp_dev_session 1`): `rp_dev_atm` places a test ATM in front of you, and `rp_dev_cashdrop [amount]` drops test cash. Both use an in-memory test profile and write nothing.
