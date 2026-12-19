# Dedicated multiplayer QA

**LOCAL-ONLY · INT-98.** Test privately on this PC using disposable local storage. Keep bundles and evidence private. No external environments or test accounts, advertised servers, publication or live launches. MAIN alone controls the editor. All host procedures below are inactive planning notes. They require separate authorization, confirmed local network isolation and distinct disposable DATA roots for the host and each client. Record simulations, paused editor observations and live evidence separately. No release claim.

Use the [operator runbook](Runbook.md) for the offline suite and acceptance records.

From the project root run `node ServerTests/Contracts/check.mjs` with Node 18+ and no dependencies. A nonzero exit signals a failed source contract or unreadable input. The checks match current names and code patterns. Review equivalent refactors manually. They cannot prove client artifact stripping or who receives RPC traffic.

Run `node --test ServerTests/Contracts/hosting.test.mjs` for the in-memory QA-02 fixtures. The hosting check expects one direct lobby call in `OnHostInitialize` inside `#if SERVER`, guarded by `Application.IsDedicatedServer && !Networking.IsActive` and configured to destroy the lobby when the host leaves. It pins the current initializer and guard order.

## Two-client run for the coordinator

Use an isolated local.darkrp_next dedicated bundle with fresh data, default settings, enabled modules and a map with level static ground. For local QA use [two indexed clients on one PC](Runbook.md#one-pc-indexed-local-clients-qa-131). A and B are distinct non-admin identities verified on the dedicated host. Indexed accounts can receive scoped prop grants. Verify staff denial for both (CFG-198). Positive authenticated staff, Steam and Workshop qualification remain outside scope. Begin with the test server stopped. Capture both screens, F6 replies, chat and host diagnostics. Wait at least half a second between commands. Record build, map, time, actual results and paired logs per row. Run in order.

| ID | Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- | --- |
| no-player-host | QA-HOST, test server offline | A looks for player hosting and attempts local multiplayer creation if offered. B checks for a joinable session hosted by A. | Hosting unavailable or rejected. Neither client creates a lobby. | Close launch menus. Stop any unintended session and flag failure. |
| dedicated-join | QA-HOST, clients disconnected | Operator starts one dedicated instance. A joins first, B joins after A spawns. | Both spawn on the same dedicated instance. Confirm distinct account and connection IDs, two fresh profiles, one dedicated session and no client host or extra lobby. | Keep both connected. |
| private-status | Both spawned | A runs `rp help`, then each runs `rp status` in turn | Both start Citizen at $500. Each sees only their own transient reply. Neither private response reaches retained chat or logs. | Close the reply panel after capture. |
| menu | Both spawned | A opens `rp_menu`, presses Escape and checks mouse aim. Reopen and choose Status by keyboard. Repeat at a smaller resolution and again after the reconnect case. | Menu fits, cursor releases, aim resumes and only A receives one status reply per selection. No stale menu after reconnect. | Close any open panel. |
| rejection | Both Citizens | A tries `rp start`, switches with `rp courier`, then aims at their feet and retries start | Both starts denied, no route or credit. B sees no A feedback. | Keep A as Courier. |
| delivery | A aims at an identifiable ground point 300–900 units away | A runs `rp start`, then `rp deliver` from pickup. B tries `rp deliver`. After 3 seconds A walks within 110 units of the drop, aims within 40 units of the point and runs `rp deliver` twice. | Early or distant attempt and B denied. A earns $75 once, retry denied. Only A sees route and payout. B remains at $500. | Both record `rp status`. |
| reconnect | A starts another valid route | A disconnects, rejoins with the original index while B stays and tries `rp deliver` | A retains the same account ID on a new connection and returns Citizen at $575 without a route or stale reply. B stays connected and receives no A replies. | A checks status. |
| prop-grant | A spawns two ordinary props | B tries axis locks on both. A uses Inspect → Share prop to allow B axis locks on one, then revokes. B retries both after each change. | Denied on both, allowed only on the selected prop, then denied on both again. | A revokes all and removes props. |
| restart | Both connected | Operator stops dedicated server. Confirm both disconnect and no session remains before restarting with the same data. Both rejoin and run `rp status`. | Neither becomes host. Both return Citizen, A at $575 and B at $500. | Disconnect both, stop test instance and retire disposable data. |

Before signoff inspect the client artifact for private implementations and verify delivery recipients with RPC diagnostics. A quiet B console alone cannot exclude local filtering.


## Supplemental dedicated map checks (QA-14)

Run separately from the default-payment checklist. Keep its nine IDs and two signoff records unchanged. Use a disposable installation with default operator pay of 75 and two verified maps designated **Map A** and **Map B**. Use their actual normalized package or numeric IDs for [map overrides](../Configuration/README.md) under `FileSystem.Data/darkrp/maps/<id>.json`. Set A to `{"DeliveryPay":81}` and B to `{"DeliveryPay":92}`. Use two non-host accounts, P and Q. Only the operator runs settings commands on the dedicated host.

Record UTC, build, requested and loaded IDs, startup warnings, `rp_settings_status` output and both client logs per step. Repeat the courier procedure in the delivery row when checking pay. Compare balance changes, since profiles persist. For transitions use the same server process unless a restart is specified.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Fresh Map A launch | Operator checks status after scene startup. P completes a route while Q observes. | A selected, pay 81, P gains 81 once and Q receives no private reply. | Record balances and clear routes. |
| A active, valid B | Operator changes to B and checks status. Q completes a route. | B selected, pay 92, Q gains 92 once. No A value persists. | Keep B files and data. |
| B active | Operator stops and restarts on B. Both players rejoin. Check status and balances. | B still pays 92, balances persist, jobs reset. | Keep B active. |
| Same B, valid snapshot | Operator changes B pay to -1, runs `rp_settings_preview`, `rp_settings_reload`, then status. | Validation fails. B retains 92. Preview makes no change. | Leave B invalid and switch to A. Confirm A pays 81. |
| A active, invalid B | Operator changes to B. Check status before and after P attempts to join or work. | B reports no active settings. Gameplay cannot use 81, 92 or operator defaults. No reward. | Keep B selected and record failed attempt. |
| Failed B selection | Operator restores B pay to 92, previews, checks status, reloads and checks again. P reconnects and completes a route. | Preview alone leaves settings unavailable. Reload activates B and P gains 92 once. | Clear routes and retain logs. |
| Controlled fallback available | Operator requests a map known to fail and observes which launch map actually loads. P and Q rejoin. | Status and pay match the single loaded launch map. Missing or ambiguous launch maps must leave settings unavailable. | Disconnect both clients, stop the instance and retire disposable data. |

Mark unavailable scenarios pending, including fallback if no controlled reproduction exists. For offline coverage run `node ServerTests/Contracts/run.mjs` and separately `pwsh -NoProfile -File ServerTests/Contracts/CheckMaps.ps1` with PowerShell 7. The latter compiles startup and settings in memory against doubles. Neither check proves that the engine has loaded the launch map before host initialization or that transitions invoke the hook.

## Courier event recipients (QA-18 through QA-20)

Run `pwsh -NoProfile -File ServerTests/Contracts/CheckDelivery.ps1` in a fresh PowerShell process. It extracts the [public example](../DeliveryEvents.md), compiles it with the actual server command handler, delivery API, event publisher and profile logic, and simulates the engine, settings access, storage and reply boundary. A passing simulation cannot establish disk durability or network recipients. Add `-EngineCompile` with `FACEPUNCH_ENGINE` set for a separate compile of the example, MarketActivity and delivery API against installed engine assemblies with a manager shell. The Node suite checks reply source patterns separately.

For live verification use a fresh isolated dedicated instance with the delivery API present, default balances, two distinct clients A and B, and the documented listener bound on the server. Confirm the test build includes the event code before collecting evidence. Use paired consoles, host logs, private journal inspection and actual recipient diagnostics. Keep account IDs, tickets and receipts out of shared evidence.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| A carries a parcel, B is idle | A attempts an early drop. B tries to deliver without a route. | No credit or event. Each denial goes only to its caller. | Keep A's route active. |
| A reaches the drop | Follow the delivery row and retry after the cooldown. Compare the server receipt and the two balances. | One saved credit, one server listener message for 75, A at 575 and B at 500. Only A receives the payout reply. Neither client receives the server event or its account and receipt fields. | Save redacted observations and clear the route. |
| Rebind the example once and switch roles | B completes one delivery while A watches. Then unbind the example and repeat with B. | Only B receives each payout. The rebound listener logs once for the first delivery and stays silent after disposal. Both legitimate deliveries pay once each. | Dispose listeners, disconnect clients and retire the test data. |

Keep the role reversal in a separate disposable run or after the base restart case so its extra payouts do not alter baseline expectations. Attach recipient diagnostics to the existing `rpc-recipients` record and inspect the client build for `DeliveryCompleted` and `TryObserveDeliveries` under `client-artifact`. If host instrumentation or recipient diagnostics are unavailable, leave that evidence pending.

## Private shop browsing (QA-21 through QA-23)

Run from the project root in a fresh PowerShell process with a current C# compiler.

```powershell
pwsh -NoProfile -File ServerTests/Contracts/CheckCommerce.ps1
```

This separate in-memory compile defines SERVER and exercises the actual `rp_shop` command, dispatch, session checks, reply code, startup, catalog and pricing with the two PaperMill resources. The engine, configuration loading, time, storage, mounted resource enumeration and RPC transport are simulated. The test checks the owner filter and recipient argument at send time. Only live recipient diagnostics can establish network delivery.

For supplemental acceptance use a fresh isolated dedicated build containing Commerce, a mounted [PaperMill pack](../../Examples/Addons/PaperMill), and the [sample prices](../Configuration/shop-prices.example.json) in server `FileSystem.Data/darkrp/shop-prices.json`. Enable Characters, Economy, Commerce and Inventory. Start with two distinct non-admin accounts A and B and record their balances. Keep host and paired client logs with UTC timestamps and an RPC recipient trace. Space commands at least half a second apart except during the cooldown test.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Both spawned, approved sample loaded | A runs `rp_shop` while B watches. B then runs `rp_shop 1`. | Only the requesting connection receives its own reply. Notebook costs 25 with limit 8, then postcard costs 5 with limit 50. Neither balance changes. | Save both recipient traces. |
| Both connected | A tries `rp_shop -1`, `rp_shop 2147483647` and `rp_shop 2`. Then send two page-one requests within 250 ms while B requests page one. | Invalid pages give usage. Page two has no listings. A's second rapid request is suppressed if both arrived inside the window. B remains independent. | Confirm server timing or mark timing pending. Retry after cooldown. |
| Operator sets postcard StockLimit to 0 on disk | B attempts `rp_shop_refresh`. A browses before and after the operator runs the command on the host console. | B cannot activate changes. Only the host refresh hides the postcard. | Retain this one-item snapshot. |
| Operator sets notebook Cost to 0 | Host runs `rp_shop_refresh` and A browses again. | Host records rejection. A still sees only the notebook at 25. No free listing appears. | Restore sample prices, refresh and verify both entries return. |
| Test installation with backed-up settings | Operator disables each required module separately via `rp_settings_reload`. A tries to browse after each change. | No listing under any disabled module. Characters may prevent admission or suppress replies. Other gates return private unavailability. | Restore settings after each attempt, reload and reconnect as needed. Compare balances, stop capture and retire the instance. |

Keep this evidence supplemental to the existing acceptance IDs. If transport diagnostics are unavailable, leave recipient verification pending even when the other console is quiet. A listing limit describes configuration only. Browsing must never debit an account or grant an item.

## Private payments and restart (QA-CENTRAL)

Run separately on a fresh dedicated instance with accounts A and B at 500 each, Characters and Economy enabled. Include an uninvolved third client C for [private delivery and reconnect evidence](Runbook.md#private-delivery-and-reconnect-evidence-qa-220). Capture sender, receiver, C and host observations plus RPC destinations. Leave bystander privacy pending without C or recipient diagnostics. Redact Steam IDs and quote codes in shared evidence. Wait at least half a second between commands.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Both profiles ready | B uses `rp_pay` and verifies the displayed ID against the host record. A opens Payments in `rp_help`, presses P, enters B’s exact ID and 75, and requests a quote. | A alone sees the quote and code. B receives no quote. Both balances stay 500. No automatic confirmation. | A waits over 30 seconds and tries `rp_pay_confirm <code>`. Expect expiry with no balance change. |
| A requests another quote using `rp_pay <B-account-ID> 75` | B disconnects and rejoins before A confirms within 30 seconds. | The old quote fails. A and B retain 500. Record timing so expiry cannot mask a reconnect defect. | Discard the old code. Repeat if the reconnect took too long. |
| Both online again | A requests a fresh quote, confirms once, then repeats the same confirmation. | One matching transfer. A has 425 and receives the debit reply. B has 575 and receives the credit reply. No other account receives either reply. Replay cannot change balances. | Record both `rp status` replies. Request a new quote and leave it unconfirmed. |
| One pending quote | Operator restarts the server using the same private profile and transfer data. Both reconnect. A retries the pending code. | The pending quote is unavailable. Balances remain 425 and 575. Record restart time separately from expiry. | Preserve redacted evidence, then stop the isolated instance. |

These observations supplement the existing acceptance records. A client showing no text does not prove the server excluded it from RPC delivery.

## Private purchases and inventory (QA-CENTRAL)

Use a fresh isolated build with the purchase commands, two distinct accounts A and B at 500, no holdings and the approved PaperMill example. Enable Characters, Economy, Commerce and Inventory. Capture host and paired client logs with UTC and actual RPC destinations. Redact codes and account IDs. Allow at least half a second between requests.

| Setup | Actor and action | Expected | Cleanup |
| --- | --- | --- | --- |
| Both profiles ready | A requests `rp_buy papermill.notebook`. B checks inventory. | Only A receives the 25 quote. No charge or grant. B sees only B's empty inventory. | Keep A's private code for the next step. |
| Quote younger than 30 seconds | A uses `rp_buy_confirm <code>`, repeats it, then checks `rp status` and runs `rp_inventory`. | One debit to 475, one notebook, one committed receipt. Only A receives the purchase replies. B remains at 500 with no notebook. | Record redacted balances, counts and server receipt correlation. |
| Same private data | Operator restarts the instance. A and B rejoin. A checks inventory from the guide, then B checks their own. | A retains one notebook, B has none. Verify separate destinations, native B shortcut, PgUp/PgDn, Back and stale panel dismissal. | Keep data for the final rejection. |
| A requests a fresh notebook quote | Host changes only the notebook limit from 8 to 7 and refreshes before confirmation. A submits the pending code before expiry. | Reject the changed offer. A still has 475 and one notebook. No other client receives the denial. | Restore the price file and refresh. Disconnect both clients and retire the disposable instance. |

If acknowledgement is lost, reconcile inventory and balance before requesting another quote. A fresh quote can authorize a second purchase. Keep this run supplemental to the original eleven records.

## Guide actions (QA-26)

On the disposable two-account instance above, before purchasing, A opens Shop, presses Q and enters `papermill.notebook`. Try Escape with Enter first, then reopen and submit with Enter and click together. Expect zero requests on cancellation and one private quote on submission. Wait over 30 seconds without confirming. Both balances and inventories must remain unchanged.

With a registered door in view within 110 units, A opens Property. Opening alone and Escape with a click must send nothing. Reopen and double-click Inspect door. Expect one request and one reply to A only, matching `rp_property`. Repeat aiming away and after changing maps. Verify no stale group or price, title changes or charges. Capture host recipient evidence and both clients' views, then retire the disposable instance after the purchase checks.

## Advisory polls (QA-28)

On a fresh dedicated instance mount Willow Quay and its exact reviewed proposal. Use a 20-second duration and 75% quorum. With A and B ready, host opens `rp_poll_open willowquay.riverside`. Record one opening announcement. A enters `rp_ballot` and explicitly submits choice two. B enters `rp_vote` and votes for the same choice. Compare host destinations with both clients. Only the requester receives each view and acknowledgement.

Reconnect A and retry before expiry. Expect no second vote. At 20 seconds expect one public result of 2/2 for A drinking fountain, without account names. Reopen, retry the old ID, then disable Voting and reload. Expect no stale vote or aggregate for the canceled poll. Check outstanding UI after session changes and network delay. Restore defaults, remove the disposable policy and retire the instance.
