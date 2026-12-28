# Observing committed activity

Compile `Examples/Addons/Compiled/MarketActivity.cs` alongside the game SDK. The example tracks a bakery sign from an immutable `ShopStatusChanged` record. Only the shop ID and opening state travel with the notification. The sign has no access to money, accounts or the operation that changed the shop.

## Local demonstration

```csharp
using CityExamples;
using DarkRPNext;

var owner = new PostCommitEvents<ShopStatusChanged>.Publisher();
var sign = new MarketActivity();
if ( !sign.TryAttach( owner.Events, out var handle ) )
    throw new System.InvalidOperationException( "Duplicate bakery sign" );

using ( handle )
{
    // Simulate an opening that has already committed.
    var failures = owner.Publish( new ShopStatusChanged( "quayside.bakery", true ) );
    // With just this listener, failures is empty and sign.IsBakeryOpen is true.
}
```

Keep one publisher per event type and scene in the committing module. Share only `owner.Events` with trusted compiled observers. Call `Publish` once after a successful commit, never for rejected work, rollback or a retry that made no new change. Only the original owner decides whether the operation succeeded. A failed listener must never cause a second commit.

## Job changes on a dedicated host

Compile [DirectoryRefresh.Server.cs](../../Examples/Addons/Compiled/DirectoryRefresh.Server.cs) with the trusted server view. The example turns one or more job notifications into a single refresh request. It stores no player identity, pays nothing and never changes membership.

1. On the game thread create one `CityExamples.DirectoryRefresh` per scene and call `TryAttach(scene)` once when the dedicated scene is active. Keep the instance on the view owner. A duplicate listener ID fails. If attachment fails, keep the view closed or refresh explicitly before use.
2. Populate the initial view from current state. On later view updates, `TakeRefresh()` returns true once for any pending changes and clears the flag. Recheck viewer permissions and resolve current connections before reading [current job labels](StaffDirectory.md). Always recheck access when displaying data, even if no event arrived.
3. Call `Dispose()` on module unload and scene exit. This clears pending refresh state. Create a fresh observer in the next scene.

### Publisher and listener responsibilities

`DarkRPNext.Api.Rp.Server.TryObserveJobChanges(scene, listenerId, order, observer, out subscription)` supplies the observer with an immutable `JobChanged(long Account, string PreviousJobId, string CurrentJobId)`. Keep accounts on the host. A transition describes a past change and confers no authority. Never use a notification to pay, enroll, remove or authorize a player.

The dedicated job transition handler already calls `DarkRPNext.JobChangeEvents.Publish(scene, change)`. It emits once after a successful change with distinct canonical IDs such as `drn.citizen` and `drn.courier`. Skip rejected requests, retries with no change and rollbacks. Subscribing alone produces no events. No replay or deduplication occurs.

Inactive scenes, nonpositive accounts, malformed or identical IDs and recursive publication on the same stream are ignored. A listener exception leaves later observers running and logs only the listener ID with a generic warning. Scene teardown clears pending callbacks. Never retry the original change because a listener failed.

For verification, attach the observer and publish two committed changes before the next view update. Expect one refresh request, then none. Dispose the observer and confirm subsequent changes leave it idle. Repeat after a scene change and verify the previous instance receives no callbacks.

## Courier deliveries

The [delivery guide](../DeliveryEvents.md) shows an aggregate-only callback. For a standalone listener use [CourierCounter](CourierCounter/README.md). Bind once after the active scene has a manager, rebind after replacement and dispose before teardown. Each new binding starts at zero. Choose one implementation per scene because they share a listener ID. Missed notifications have no replay.

## Confirmed purchases

Compile [BinderyMilestone.Server.cs](../../Examples/Addons/Compiled/BinderyMilestone.Server.cs) with the trusted server module. Its private counter tracks the first 100 distinct receipts for [the Bindery bookmark](Bindery.md) during one observation period. It never grants an item, adjusts money or stores an account.

1. Create one `CityExamples.BinderyMilestone` for the active dedicated scene. Call `TryAttach(scene)` on the game thread and retain the instance on success. A duplicate `bindery.milestone` subscription fails. No history is replayed.
2. Read `Progress` locally. Repeating a receipt leaves the count unchanged, including after other receipts arrive. A different product has no effect. At 100 the counter stops accepting receipts and never evicts earlier IDs.
3. Call `Dispose()` on module unload or scene exit. This clears the private receipt set. A new observer starts at zero. This diagnostic count cannot prove durable ownership or deduplicate transactions across restarts.

`DarkRPNext.Api.Rp.Server.TryObservePurchases(scene, listenerId, order, observer, out subscription)` delivers immutable `ProductPurchased(long Account, Guid Receipt, string ProductId, int Cost, int HeldCount)` values. Cost is the confirmed one-unit charge. HeldCount is the quantity **after** purchase. The [purchase veto](Rules.md#purchase-veto-for-limited-stock) uses the quantity **before** purchase. Keep accounts and receipt IDs out of client messages and logs.

The dedicated purchase handler calls `DarkRPNext.PurchaseEvents.Publish(scene, fact)` after confirming a new commit and matching the resulting receipt and inventory. A quote code is separate from the receipt. Skip quotes, refusals, uncertain acknowledgements and retries without a new commit. The stream does not verify the ledger or deduplicate independent publications. Registration alone cannot activate runtime delivery.

Invalid facts, stale scenes and nested publication on the same stream are ignored. Exceptions are isolated per listener and produce a generic host warning with the listener ID. Do not retry a transaction because an observer failed.

## Salary payments

**Staged until INT-55 activation.** The [salary observer](../../Code/Roleplay/Extensions/SalaryEvents.Server.cs) accepts subscriptions on the active dedicated host. Registration starts no payroll. Delivery requires the host salary lifecycle to be enabled and a new payment to commit. Preview alone emits nothing.

Compile this helper in a trusted `.Server.cs` file. Keep one instance per scene, call `TryAttach(scene)` on the game thread and check the result. Call `Dispose()` before hotload or teardown. Create a fresh instance for the next scene.

```csharp
using System;
using DarkRPNext.Api;
using Sandbox;

internal sealed class SalaryCounter : IDisposable
{
    private IDisposable subscription;
    internal long Count { get; private set; }

    internal bool TryAttach( Scene scene ) =>
        subscription is null && Rp.Server.TryObserveSalaryPayments(
            scene, "office.salary_count", 10, Observe, out subscription );

    private void Observe( SalaryPaid payment ) => Count++;

    public void Dispose()
    {
        subscription?.Dispose();
        subscription = null;
        Count = 0;
    }
}
```

The immutable fact is `SalaryPaid(long Account, Guid Receipt, string JobId, int Gross, int Tax, int Net)`. Account must be positive, receipt nonempty and job ID [canonical](README.md#canonical-addon-ids). Gross and net must be positive, tax nonnegative and `Gross - Tax == Net`. Keep individual facts, accounts and receipts out of logs and client messages.

The host must confirm a new durable credit, match its receipt and use the job at settlement. Skip previews, failed or uncertain writes and retries of an existing payment. The observer counts notifications only. It cannot authorize pay, verify a ledger or deduplicate receipts. The [subscription contract](#subscription-contract) applies. Nested publication on this stream is ignored. A failing listener produces a warning with its ID and later listeners still run.

## Custody changes

The compiled server SDK supports subscriptions. The internal custody transition service emits committed changes. Registering a listener starts no gameplay. A listener can observe a committed change only. It cannot authorize, veto or repeat one.

Compile this example in a trusted `.Server.cs` file with `SERVER` defined. It counts expirations locally without retaining account IDs.

```csharp
using System;
using DarkRPNext.Api;
using Sandbox;

internal sealed class HarborExpirations
{
    public int Count { get; private set; }

    public bool TryAttach( Scene scene, out IDisposable handle ) =>
        Rp.Server.TryObserveCustodyChanges( scene, "harbor.expirations", 10, change =>
        {
            if ( change.Outcome == CustodyOutcome.Expired ) Count++;
        }, out handle );
}
```

Create one instance per active dedicated gameplay scene. Call `TryAttach(scene, out var handle)` on the game thread and retain the handle on success. An unavailable scene, invalid or duplicate listener ID or missing callback returns false with a null handle. Call `handle.Dispose()` on unload. Scene teardown clears pending callbacks. Reattach with a fresh instance in a new scene.

The immutable `CustodyChanged` fact contains the affected account's positive `Account`, `Outcome` and `DurationSeconds`. Keep it server-side. Actor details, private timer tokens and notes are excluded.

| Outcome | Emit after | DurationSeconds |
| --- | --- | --- |
| `Detained` | A new detention commits | Approved whole seconds, 1–900 |
| `Released` | An explicit release commits | 0 |
| `Expired` | The term ends at its deadline, including while disconnected | 0 |

**Host delivery.** The [transition service](../../Code/Roleplay/Modules/Custody/Server/CustodyTransitions.Server.cs) calls internal `DarkRPNext.CustodyEvents.Publish(scene, fact)` after each successful detention or release. When advancing the [timer ledger](../Custody/Timers.md), it emits a separate expiry per removed entry while the scene remains available. A proposal, rejected operation, repeated read or scene cleanup emits no change. Never publish a second notification from an observer.

Invalid facts and recursive publication are ignored. A throwing listener produces a warning with its listener ID only. Later listeners still run. Never retry the transition or publication because an observer failed.

## Combined custody example

Compile [CustodySummary.Server.cs](../../Examples/Addons/Compiled/CustodySummary.Server.cs) alongside its trusted caller in the same dedicated server assembly with `SERVER` defined and the game SDK available. Keep the source out of public packs. No manifest, map marker or separate policy example is required.

Save this caller as `HarborModule.Server.cs` beside the copied example. Keep one `HarborModule` instance on the owning host module. Call `Start(scene)` on the game thread after the dedicated scene becomes active. Keep the instance alive across updates and dispose it when the owner unloads. Compiling the two files alone registers nothing.

```csharp
internal sealed class HarborModule : System.IDisposable
{
    private readonly CityExamples.CustodySummary summary = new();

    internal bool Start( Sandbox.Scene scene ) => summary.TryAttach( scene );
    internal (long Detained, long Released, long Expired) Totals =>
        (summary.Detained, summary.Released, summary.Expired);
    public void Dispose() => summary.Dispose();
}
```

- **Setup.** Check the result of `Start(scene)`. The [veto](Rules.md#proposed-custody-veto) rejects proposals longer than 60 seconds. The [observer](#custody-changes) counts only committed outcomes in `Detained`, `Released` and `Expired`. No account IDs, event records or notes are retained or logged.
- **Conflict.** Repeating setup in the active scene returns false and leaves the existing pair intact. If `harbor.term_limit` is taken, setup stops. If `harbor.custody_totals` is taken or the observer is unavailable, the new rule is removed. Resolve the conflict before retrying.
- **Scene replacement.** Call `Start(newScene)` after the active scene changes. This drops both old handles and clears totals before attempting registration. A failed replacement leaves the instance detached.
- **Teardown.** Call `Dispose()` on unload. Repeated disposal is safe. Use a new instance after disposal.

The example grants no authority and installs no commands, gameplay hooks or publishers. With no host emission, the counters stay at zero.

In an isolated host fixture, reserve `harbor.custody_totals` first. Expect setup to fail and a valid 61-second proposal to remain unaffected by this module. Free the listener ID and retry. Check the 60/61-second boundary, then call `Start` again in the same scene. After one committed detention and one release, expect `Totals` of `(1, 1, 0)`. Dispose twice, start a fresh instance and dispose the old one again. After a new detention and expiry, expect `(1, 0, 1)` on the replacement and zeros on the old instance.

## Subscription contract

- Use one thread. Choose a readonly record struct with immutable fields. The generic struct constraint alone cannot enforce deep immutability. Avoid mutable references, private data and gameplay objects.
- Call `TrySubscribe(id, order, callback, out handle)`. Each dot-separated part of the two-part ID must match `[a-z][a-z0-9_]{0,31}`. Invalid IDs, null callbacks and duplicate IDs on the same stream return false and a null handle.
- Delivery is synchronous, lowest order first, then ordinal ID. Keep callbacks short and synchronous. A thrown exception leaves later listeners running. The publisher receives failed IDs in delivery order. Observers cannot veto a change.
- Dispose each handle on unload. Disposal is idempotent and skips any pending invocation in the current delivery. A running callback finishes normally. Listeners added during delivery start with the next publication.
- Subscriptions are local and transient. There is no network delivery, persistence, deduplication of publications or replay. A fresh sign starts unknown. If immediate display is needed, initialize it from an approved current-state snapshot.

Run these offline checks from the game root. Neither compiles your copied `CustodySummary` and caller. Include both in your server build and verify the lifecycle above separately.

- `pwsh -NoProfile -File ServerTests/Addons/Check.ps1` exercises the local MarketActivity example and generic subscription disposal and replacement.
- `pwsh -NoProfile -File ServerTests/Contracts/CheckCivic.ps1` exercises host custody rules, events and transitions with simulated engine services.
