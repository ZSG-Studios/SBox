# Restricting a noticeboard interaction

Compile `Examples/Addons/Compiled/MarketNoticeRule.cs` with the game. This example pauses reads of the Quayside market notice during an update. The asset stays public. The rule only restricts the interaction and cannot hide the text or grant access.

## Try the example

```csharp
using CityExamples;
using DarkRPNext;

var rules = new DenyRuleRegistry<NoticeRead>();
if ( !MarketNoticeRule.TryRegister( rules, out var handle ) )
    throw new System.InvalidOperationException( "Market rule registration failed." );

var read = new NoticeRead( "quayside.market", true );
var duringUpdate = rules.Evaluate( read ); // Veto by quayside.market_update
var afterUpdate = rules.Evaluate( read with { MarketBeingUpdated = false } ); // No veto
handle.Dispose();
```

The example uses simulated inputs. For a custom integration, derive the target ID and update state from trusted server state. Preserve all actor, target and permission checks. A non-null result stops the interaction. A null result means no additional restriction. Never use it alone to authorize a read.

## Dedicated map read veto

Compile [MarketNoticeUpdate.Server.cs](../../Examples/Addons/Compiled/MarketNoticeUpdate.Server.cs) with the trusted host module that manages market updates. Keep it out of Workshop content. This companion uses the scene registry directly. The earlier example demonstrates a standalone registry.

**Public notice text stays readable.** A veto only affects the host’s [nearby map read](../NoticeboardInteraction.md) through the `rp_read` gate. It cannot hide mounted files, `rp_notices` or local previews. Keep private information out of notice assets.

On the dedicated game thread, ask for a pause before starting the update.

```csharp
if ( !CityExamples.MarketNoticeUpdate.TryBegin( scene, out var pause ) )
    return;
using ( pause )
{
    // Complete the trusted market update here.
}
```

The pause denies only `quayside.market`. For a multi-frame operation retain the handle until completion, cancellation or module unload. A second start with the same rule ID fails. Leave the original handle intact. Scene disposal clears registrations. Register again in the next scene if an update is still pending.

### Integration contract

- Call `DarkRPNext.Api.Rp.Server.TryRegisterNoticeRule(scene, ruleId, order, denies, out registration)` with a unique rule ID. A failed registration returns false and a null handle. The predicate receives an immutable `NoticeAdmission(long Account, string BoardId)`. Use the resolved ID exactly and keep account information on the host.
- In the host command, preserve profile, rate, actor, range, trace and marker checks. After resolving the exact map board and before returning its text, require `DarkRPNext.NoticeAdmissionRules.CanRead(scene, caller, board.Id)`. False stops delivery. True means only that no rule blocked this read. Keep denials private and omit rule IDs and fault details.
- A missing scene system, invalid ID, stale connection or callback exception denies the read. A recursive call on the same system denies both the nested and outer reads. The gate checks the scene, connection and account again after evaluation. Keep predicates synchronous and free of gameplay side effects.

For verification, read a valid Quayside marker before, during and after a pause. Only the middle host read should fail. Confirm a separate board still works and the market text remains visible in the public browser. Repeat with an exception, then recreate the scene and check that no stale veto survives.

## Purchase veto for limited stock

[BinderyPurchaseRule.Server.cs](../../Examples/Addons/Compiled/BinderyPurchaseRule.Server.cs) is an optional trusted server example for the [Bindery shop](Bindery.md). It introduces no purchase command, registration at startup or ledger operation. The dedicated purchase confirmation path calls the gate before committing.

Compile the example with the trusted scene owner. On the dedicated game thread call `CityExamples.BinderyPurchaseRule.TryRegister(scene, out var handle)` once when the restriction starts. If registration fails, leave the affected offer unavailable until the owner resolves the problem. Retain the successful handle and dispose it when supply recovers or the module unloads. A new scene needs a fresh registration.

The example registers `bindery.short_supply` at order 100 with `DarkRPNext.Api.Rp.Server.TryRegisterPurchaseRule(scene, ruleId, order, denies, out registration)`. The predicate receives an immutable `PurchaseAdmission(long Account, string ProductId, int Cost, int HeldCount)`. Cost is the server’s current unit price. HeldCount is the account’s quantity of that product before the proposed purchase. Keep account and rule details private.

An account holding one or more bookmarks receives a veto for `bindery.bookmark`. At zero bookmarks, or for another product, this rule adds no restriction. It cannot override a lower host limit, change a price, reserve stock or authorize payment.

### Host checks around callbacks

1. Resolve the current buyer on the host. Consume the matching confirmation code once before callbacks. Validate the quote, session, profile, settings and active listing. Obtain the exact product ID, cost and held count from trusted state.
2. Require `DarkRPNext.PurchaseAdmissionRules.CanBuy(scene, actor, productId, cost, heldCount)` at confirmation. An earlier preview cannot replace this check. A false result stops the attempt before any debit or inventory write. A veto, exception, recursive call, invalid input, stale buyer or disposed scene denies the attempt. Recursion also invalidates the outer check.
3. **Revalidate after callbacks.** A true result means only that the additional gate passed. Check the active host and scene, connection and account, ready session, exact buyer profile and settings, enabled modules and quote lifetime again. Resolve the listing again and compare the definition, price and stock limit with the consumed quote. Recheck balance, held count, capacity and receipt eligibility using the host’s normal transaction checks. Abandon a stale offer and require a fresh quote.
4. Keep callbacks short, synchronous and free of side effects. Only the host transaction owner can commit. Preserve its existing receipt and recovery behavior. Never repeat a purchase because a callback failed.

For integration testing, change the listing or profile during a callback that returns false from the predicate (no veto). The host must still reject the stale transaction without a charge or item grant. Repeat with a thrown exception and a nested attempt. After disposal, confirm all normal shop checks still apply.

## Proposed custody veto

Compile this example in a trusted `.Server.cs` file with `SERVER` defined. The sample vetoes proposals above 60 seconds. This threshold belongs to the example. The host supplies the proposed duration from its own [duration policy](../Configuration/custody-policy.schema.json). Registration alone activates no command or gameplay.

```csharp
using System;
using DarkRPNext.Api;
using Sandbox;

internal static class HarborCustodyPolicy
{
    internal static bool TryLoad( Scene scene, out IDisposable handle ) =>
        Rp.Server.TryRegisterCustodyRule( scene, "harbor.short_custody", 10,
            static proposal => proposal.DurationSeconds > 60, out handle );
}
```

Call `HarborCustodyPolicy.TryLoad(scene, out var handle)` once on the dedicated game thread. Check success and retain the handle for that scene. Registration fails with a null handle for an invalid or duplicate rule ID, missing callback or unavailable scene. Call `handle.Dispose()` on module unload before registering a replacement. Disposing twice is safe. Handle changes affect the next evaluation. Scene disposal clears all rules.

The immutable `CustodyAdmission` contains only `ActorAccount`, `TargetAccount` and `DurationSeconds`. Keep predicates synchronous and read-only. A predicate returning `true` vetoes the proposal. Returning `false` leaves all other checks in force. Exceptions deny without exposing exception details or reason text.

The internal `DarkRPNext.CustodyAdmissionRules.CanDetain(scene, actor, target, durationSeconds)` requires distinct current connections with positive, different accounts and a duration of 1–900 seconds. A recursive check also invalidates the outer evaluation. A disconnect, account replacement or scene teardown during callbacks fails the check. The host must verify authority, sessions and policy independently and recheck them after callbacks. A successful gate grants no permission.

To verify in isolation, use valid host inputs with only this rule. At 60 seconds expect no extra veto. At 61 expect rejection. Dispose the handle and repeat at 61 to confirm removal. No timer or player state should change.

## Registry contract

- Create one `DenyRuleRegistry<TContext>` per interaction scope. Use an immutable value type for the context. Keep registration, evaluation and disposal on one thread.
- `TryRegister(id, order, denies, out handle)` accepts two dot-separated ID parts, each matching `[a-z][a-z0-9_]{0,31}`. Invalid IDs, missing predicates and duplicate IDs return false with a null handle. Existing rules remain intact. Reject an incomplete setup if a required rule fails to register.
- `Evaluate(context)` runs lower order values first, breaking ties by ordinal ID. A predicate returns true to veto or false to continue. The first veto ends evaluation. A thrown exception also stops evaluation and sets `RuleDenial.Faulted`. The result identifies the rule without exposing exception details.
- Keep each handle until unload. Dispose it before registering a replacement. Repeated disposal is safe. An evaluation uses the registrations present at its start. Changes take effect on the next evaluation.

Run `pwsh -NoProfile -File ServerTests/Addons/Check.ps1` from the game root. The checks exercise the compiled example using the Quayside asset ID. Reload cycles are simulated without engine hotload or gameplay wiring.
