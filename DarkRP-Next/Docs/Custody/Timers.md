# Scene custody timers

[CustodyLedger](../../Code/Roleplay/Modules/Custody/Server/CustodyLedger.Server.cs) is an internal server-only service. It has no startup registration, command, network interface, player restrictions, movement or persistence. It makes no authorization decisions.

## Ownership and time

Create one ledger per dedicated gameplay scene on the host game thread. Never share it across scenes. A future caller must verify authority, resolve the target's current positive account number and obtain an approved whole-second duration before creating a timer. The [duration policy](../../Code/Roleplay/Configuration/CustodyPolicy.Server.cs) defaults to 120 seconds and accepts 1–900. Policy changes affect future detentions only. The ledger reads no configuration files.

Supply the same scene-local monotonic clock in seconds to every operation. Start at zero or later. Equal timestamps are valid. Negative, decreasing, nonfinite or greater than 2^53 seconds are rejected without changing state. A new deadline must also fit that range so whole seconds remain distinguishable. If a clock resets unexpectedly, treat the rejected operation as unavailable and resolve the clock source. Never recreate an active ledger to accept a rewind.

## Host calls

| Call | Result |
| --- | --- |
| `TryDetain(account, durationSeconds, now, out timer)` | Creates one immutable token and absolute deadline. Returns false with a default timer on rejection. |
| `TryRead(account, now, out timer)` | True with a timer means active. True with null means absent or expired. False with null means the lookup was invalid or the ledger was disposed. |
| `TryRelease(account, token, now)` | Only the matching active account and nonempty current token can remove an entry. A delayed retry cannot release a later detention. |
| `TryAdvance(now, out expired)` | Removes all timers due through `now`, including disconnected accounts. Returns a read-only batch of `CustodyExpiry` rows. A rejected clock or disposed ledger returns false with an empty batch. |
| `TryAdvance(now)` | Performs the same cleanup and discards the report. |
| `Dispose()` | Clears all entries and permanently closes this instance. Repeated calls are safe. |

Valid time-bearing requests advance the clock and clean expired entries before checking duplicates, capacity or token matches. No background timer runs. Advance from the owning lifecycle even during idle periods when expiry reporting is required. `Count` reflects the last accepted time. At most 256 accounts can be active. A full ledger refuses new entries until space is available. No active account is evicted.

Keep the token on the server. Reconnect and respawn use `TryRead` with the same account. Neither event restarts the timer. Do not release on disconnect. Derive remaining seconds from `timer.Value.ExpiresAt - now` after a successful active read. Dispose on scene teardown and start empty on the next scene or process restart.

## Expiry reporting order

**Collect expiries before any other ledger operation at each new timestamp.** The host game thread owns this sequence.

1. Read the monotonic clock once into `now`. Call `ledger.TryAdvance(now, out var expired)` first. On false, stop the operation. A rejected clock says nothing about whether an account is still detained.
2. Consume the detached batch once. Each immutable row contains the positive `Account` and the original server-only `Token`. Match both to the prior detention before clearing related state. Never apply an old row to a later detention on the same account. Keep both fields private. A batch contains at most 256 rows and has no ordering guarantee.
3. Pass that same `now` to reads, manual releases and new detentions for this step. If time advances, collect again before using the new timestamp. Repeating the reporting call at the same time succeeds with an empty list.

A manual release **before** its deadline removes the entry immediately. It will never appear in an expiry batch. At the deadline, expiry wins. A release with the expired token fails, even if the account begins a new detention at that instant. A missing release location must never extend custody. See [release fallback obligations](Placement.md#release-and-fallback-obligations).

The ledger only reports rows removed by that reporting call. Reads, detentions, releases and the one-argument advance can all remove expired rows silently if called first. There is no callback, retained queue, replay or retry after the caller drops a batch. Disposal clears active timers without reporting expiry. Previously returned batches remain unchanged.

## QA scenarios

1. Detain account 1 for 120 seconds at 0.5. Reject a duplicate requesting 900 seconds. Reconnect at 4 and respawn at 110. Both reads must return the original token and deadline 120.5.
2. Check the last representable instant before 120.5, then 120.5 itself. Expect active then absent. Detain again at 120.5. Reject the old token and a different account's token. Release once with the current token and reject its replay.
3. Fill 256 slots at zero with alternating 1 and 900 second durations. Reject a 257th active entry. At time 1, admit that account and expect 129 entries. Verify the long timers still expire at 900.
4. Supply a backward timestamp, NaN and both infinities. Each operation must reject the input. Resume at the previous valid timestamp with the original timer intact. A forward jump past expiry must clear the timer permanently.
5. Open the same account in two independent ledgers. Dispose one twice. Its old references must reject all operations while the other ledger stays intact.
6. Fill 256 entries at 0.25 with two-second durations. Collect at 2.25 and compare the complete set of account and token pairs. Repeat at 2.25 and expect an empty batch. Detain the same account again and verify its old token cannot release the new timer.
7. Release a timer manually before its deadline. Advance through the deadline and verify no row for that timer. In a separate run, let a read expire the timer first and verify that a later reporting call cannot recover the discarded row.

Temporary .NET simulation passed 98 assertions, including 27 checks for the reporting overload and its interaction with existing calls. Dedicated scene ownership and live lifecycle behavior remain integration checks.
