# Recovering a property purchase

Sales remain disconnected. The host has three separate histories for agreed terms, title acquisitions and funds. A funds hold is visible to the property journal only. Ordinary profile purchases and transfers still need a common spendable balance before sales can open.

## Verify one recovery attempt

1. Stop competing writers and verify that the installation, backup, account opening positions and prior receipts belong together. A complete-looking folder can be an old backup.
2. Recover the intent, title and funds journals. Supply independently verified account positions and posting IDs to the funds journal. Keep access and spending blocked on any missing or uncertain evidence.
3. Construct `new PropertyRecoveryBoundary(intents, titles, funds)` and call `Assess()`. The [boundary](../../Code/Roleplay/Core/Server/PropertyRecoveryBoundary.Server.cs) compares all three generations before and after collecting the entries. A replay or append invalidates the boundary. The two-journal overload remains for offline evidence only.
4. If the plan blocks everything, stop. Review blocked accounts and groups individually. Preserve orphans for investigation. A matching historical acquisition remains valid after later ownership changes.
5. For an authorized, current attempt use `TryPrepareFunding` with the original terms, desired phase and a distinct posting ID. A hold requires a matching priced intent, a still-vacant revision and enough spendable funds. Settlement requires the exact historical acquisition and held terms. A candidate performs no write and grants no access. Recheck the boundary and authorization before any transition.
6. After each confirmed write collect a new boundary. On an uncertain write, stop and recover all histories before deciding the next action. Never generate a fresh transaction to retry an ambiguous attempt.

## Offline example

An isolated in-memory store started with 100 units. A 75-unit hold left 25 spendable. A simulated authorized acquisition allowed settlement once. Reopening all three journals preserved 25 posted and zero reserved. A second settlement, a changed price and early settlement were rejected. This exercise used a synthetic title authorization and did not modify a game profile.

See [payment intents](PropertyPayments.md) for the posting model and [continuity](../Property/Continuity.md) for the title history prerequisites.
