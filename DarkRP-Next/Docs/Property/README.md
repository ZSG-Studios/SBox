# Property titles and recovery

The server module in `Code/Roleplay/Modules/Property/Server` supplies a journal, access policy and scene adapter. The dedicated host recovers the journal on scene initialization. Trusted server code can change co-owner rights. There is no purchase flow or physical lock control here. See [property inspection](../PropertyInspection.md) for inspection, access commands and host recovery.

## Identity and permissions

Use the canonical lowercase map ID and namespaced group ID from the approved catalog, such as `acme.city` and `pack.home`. Positive decimal map IDs without leading zeros are also supported. A group on another map has a separate history. Display names, individual door keys and runtime object IDs do not identify an owner.

| Operation | Authority | Stored effect |
| --- | --- | --- |
| Initialize | Trusted provisioning only | Revision 1, positive account owner or protected world title, no grants |
| ProvisionVacant | Trusted first-time provisioning only | Revision 1, vacant, no grants or receipt |
| Use or lock | Owner, account with that specific right, or explicit staff override | None |
| Grant or revoke | Owner only | One use or lock right for a stable account, including offline revocation |
| Transfer | Owner only | Replace owner with a different positive account and clear all grants |
| Sell | Owner only | Leave a vacant title and clear all grants |

The host must resolve each session from current trusted state. Return the default `PropertyActor` for unknown or disconnected sessions. Owner disconnect leaves existing co-owner rights intact. A reconnect restores only rights still present for that account. Staff status is checked on each request. Record `StaffOverride` decisions in the host audit log when integrating. World and vacant titles deny every player operation, including overrides.

## Looking up a door on the host

Use `PropertyTitleLookup.Get(scene)` on the active dedicated gameplay scene. A missing system means access is unavailable. Call `Lookup(target, out var observed)` with the exact marked game object. Only `Found` returns an observation. Keep it on the server because the title contains private account IDs and grants.

| Result | Meaning and response |
| --- | --- |
| `Unavailable` | No active host scene, recovered journal, enabled Property settings or binding system. Deny the request. |
| `Unbound` | The target is invalid, destroyed, in another scene or rejected by the current binding service. Check the active map, exact marker and group catalog. |
| `MissingTitle` | The marker resolves but its map and group have no journal entry. Deny access and leave storage unchanged. A configured price cannot create an owner. |
| `Found` | The title exists. Check the requested permission separately. Protected world and vacant titles still deny access. |

Call `Check(actor, target, observed, action, requestOverride)` immediately before the operation, including after asynchronous work. Use the original host-resolved connection. The adapter checks the exact target, repeats `PropertyBindings.TryResolve`, compares the door key, group instance and title snapshot, then asks the journal for a fresh policy decision. Never reuse an earlier permission decision. A different door in the same group requires its own observation. For a multi-door operation, deny the entire operation if any target fails.

### Binding changes and outages

- A successful catalog refresh replaces group instances, so a pending check fails even if the public IDs are unchanged. Start a fresh request. A changed group uses its own saved history. The old group's rows stay intact.
- The binding service can retain its previous snapshot after a rejected same-map refresh. It still validates the current map and marker on each resolution. A disabled, removed or renamed marker cannot use a cached title. Price availability never grants or removes title rights.
- Recovery failure logs a warning and makes all titles unavailable. No lookup attempts a repair, truncation or automatic retry. After verifying storage, trusted host code can call `TryRecover()` or the dedicated host can run `rp_property_recover`. A successful replay invalidates all previous observations. The existing `rp_property_refresh` command refreshes bindings and prices only.
- The adapter reads the recovered in-memory view. It does not poll storage. An outage or external edit after successful recovery may remain unnoticed until replay. A missing directory on cold start can appear as an empty journal. Verify the data mount and backups before provisioning anything.

## Trusted co-owner changes

Use the scene's `PropertyTitleLookup` on the host game thread. Do not open another journal writer. Only the current title owner can grant or revoke a right. A co-owner or staff override cannot manage grants. Both the Characters and Property switches must be enabled.

```csharp
// Trusted server caller, with originalActor, door and recipientAccount already validated.
var lookup = PropertyTitleLookup.Get(door.Scene);
if (lookup is null || lookup.Lookup(door, out var observed) != PropertyLookupStatus.Found)
    return false;

return lookup.SetCoOwner(originalActor, door, observed, recipientAccount, PropertyAction.Use, allow: false);
```

This example revokes use for the entire group, including when the recipient is offline. Lock access is independent. Pass `PropertyAction.Lock` for that right or `allow: true` to grant. The account is a positive stable Steam account ID distinct from the owner's. Resolve it from trusted data and keep it unchanged throughout the request. The adapter does not verify that a recipient profile exists. Never substitute a name, list index, network owner or current occupant. No recipient connection is required.

Capture the original owner connection, exact target and observation at request start. Across any delay, retain them and revalidate player readiness, reach and line of sight in the caller. Do not silently retarget a pending action by taking a new observation. The adapter repeats the owner session, account, module, target, binding and snapshot checks before committing. A reconnect requires a fresh request. A door in the same group cannot substitute for the observed target.

A true result confirms the desired state. An effective change appends one revision and invalidates earlier observations of that title. A repeat against a fresh observation already in the desired state succeeds without writing. A false result gives no authorization to continue. A normal rejection leaves storage unchanged. A storage failure can also return false after creating a complete row.

### When acknowledgement fails

1. Stop further changes. If the host reports an unconfirmed write or the adapter returns `Unavailable`, inspect storage and restore service before retrying. The journal blocks all titles after a failed create or readback.
2. After correcting the fault, run `rp_property_recover` on the dedicated host. Binding refresh alone does not replay titles. If recovery fails, preserve the directory and follow the backup procedure below.
3. Discard the old observation. Resolve the exact door again and compare the map, group, owner and revision with the intended request. Privately inspect the recovered title's grants for the exact recipient and action. Never send the grant list to clients.
4. If the intended state is present, no second write is needed. For example, a complete grant at revision 8 after an interrupted reply at revision 7 is already effective. If the state differs, investigate intervening changes and obtain a fresh authorized request. Never replay a stale operation automatically.

## First-time vacant provisioning

Use only from trusted server maintenance code with the single journal writer. No console command, map load, catalog refresh, lookup or price change creates a vacancy. A missing key can mean a missing backup, a renamed group or a storage outage. Verify the exact canonical key against the approved catalog and independent ownership records before selecting it for first-time provisioning.

1. Quiesce writers, confirm the data mount and verify a complete backup by replaying a separate copy. Compare the last sequence, owners and transaction receipts with the expected history. Verify the reader deployed for recovery supports version 3.
2. Recover the authoritative journal and obtain a separate observation for each approved key immediately before its write. The journal validates key syntax and absence. The maintenance caller owns catalog validation and operator approval.

```csharp
var missing = journal.ObserveMissing(approvedKey);
if (missing is null || !journal.ProvisionVacant(missing))
    return false;
return journal.Find(approvedKey) is { Revision: 1, Owner: null, IsWorld: false, Grants.Count: 0 };
```

3. Stop on rejection. A successful append anywhere in the journal or another replay invalidates prior missing-key observations. Never substitute another key or journal. Reconcile the current history before deciding on a fresh request. An existing world, owned, sold or already provisioned title cannot be replaced.
4. If a create or readback throws, preserve the files and recover before inspecting the key. A complete first vacancy may already exist. A later revision requires investigation of subsequent rows. For partial writes or failed recovery, follow the backup procedure below. Never delete a conflicting file to retry.

`Initialize(key, null)` still creates a protected world title. A provisioned vacancy permits a later, separately authorized acquisition and gives no player immediate rights. No conversion from world property is provided.

### Staged scene provisioning · CORE-90–98

The internal adapter has no gameplay or command caller. Keep it disconnected until maintenance can independently prove continuity for the recovered history. Compare the current installation, last sequence and digest against a trusted external checkpoint, reconcile title, intent and funds histories, and verify the group has never been assigned under an earlier key. An empty replay cannot distinguish first installation from a missing mount. Require independent first-installation evidence for an empty history. Stop on any uncertainty.

On the dedicated host game thread, supply [independently verified continuity evidence](Continuity.md) to the current scene writer. Pass the first-install flag explicitly. Never infer approval from a missing key or an empty replay.

```csharp
var match = lookup.CompareContinuity(expectedSequence, expectedTip, firstInstallApproved);
if (match is null) return false;
var stage = PropertyTitleLookup.VacancyProvision.Observe(lookup, target, approvedKey, match);
if (stage is null) return false;
return stage.Commit(lookup, target);
```

Observation requires the enabled Property module, the exact live marker and approved map/group, a positive price, a missing title and a current match. It writes nothing. Commit rechecks the current writer, exact binding, price and stored match before appending. Any replay or append requires fresh comparison and staging. Discard the stage on rejection or error. Storage exceptions propagate to maintenance for the recovery procedure above.

For isolated QA, start with the Clock Lane loft priced and missing. Capture two stages on the stairs. Try the balcony, deactivate or rename the marker, refresh bindings with identical prices, change the price, replay unchanged history or append another group's vacancy between observation and commit. Start each case fresh. Expect rejection and no extra row. Existing world and owned titles and an unpriced studio must yield no stage.

With unchanged state, commit once and retry both stages. Expect one revision-one vacant title visible from either door after replay. Interrupt readback after a successful create and confirm access stays unavailable until recovery, then verify the single row survives without a retry.

## Scene reservations for priced vacancies

Use `PropertyTitleLookup.ReserveVacancy` only on the dedicated host game thread. This internal adapter holds a group and one account slot in memory. It exposes no commit operation or journal handle. Inspection never reserves anything. A hold confers no rights and changes no title, grant, inventory or balance.

**Caller responsibilities.** Resolve the authenticated caller from the host request, enforce rate limits, verify the current ready profile and live player, and perform the host eye trace for reach and unobstructed line of sight. Use the exact marked object hit by that trace. Repeat those checks after any delay. Keep the original profile session, connection, target and observation private. A client-supplied object, price or account cannot establish eligibility.

```csharp
// Caller has already validated the live profile and host trace.
var lookup = PropertyTitleLookup.Get(target.Scene);
if (lookup is null || lookup.Lookup(target, out var observed) != PropertyLookupStatus.Found)
    return false;

using var hold = lookup.ReserveVacancy(originalActor, target, observed);
if (hold is null) return false;

// A short eligibility probe. Leaving scope releases the hold.
return hold.IsCurrent(originalActor, target);
```

The observation includes the current nullable `Price`. Only a positive configured price and an existing vacant title qualify. The adapter checks both module switches, original connected session and account, exact object and door key, group instance, price, snapshot and current `MaxProperties`. Two doors in the same group contend for one reservation. Only the original door can validate its handle. The result is a momentary eligibility check.

### Lifetime and cancellation

- Keep the handle inside the operation. For a delayed workflow, retain it only until the caller's deadline and use `finally` to dispose it on every exit. Cancel immediately on disconnect, changed profile, lost aim, timeout or abandonment. Disposal is idempotent. There is no automatic timer or disconnect subscription.
- After checking the profile and tracing again, pass the current connection and hit object to `hold.IsCurrent`. A wrong caller or different door fails without cancelling another caller's otherwise valid hold. End the failed request and dispose its own handle.
- Validation releases a stale hold. Each new reservation attempt also sweeps stale holds before checking contention. A reconnect requires a fresh request. Repricing, replacing the binding even at the same price, removing the marker, disabling a module or reducing capacity can invalidate the hold. A rejected refresh that retains the previous binding and price can leave a hold valid.
- Scene disposal and title recovery release every scene hold, including when recovery fails. An old handle cannot release a replacement. Keep sales disabled while transaction coordination is pending.

### Scene QA

On a dedicated host with two accounts, start with an approved priced vacancy that has two marked doors. Exercise the internal adapter from a host fixture. Reserve the first door for A and expect B to fail on the second. Disconnect A without disposing the hold. B's next attempt should succeed. Dispose A's old handle and verify B remains current. At cap one, B must also fail on a different eligible group.

Repeat with an unpriced, protected, missing or owned title and expect no hold. Change the price or reload the binding, lower the cap to zero, replay titles, fail replay and dispose the scene in separate runs. Verify that stale handles fail and that the adapter leaves row bytes, balances and rights unchanged. Caller integration must separately reject dead players, replaced profiles, out-of-range traces and obstructions.

## Lower-level journal reservations

The scene adapter uses the following internal journal protocol. A reservation gives no access rights. It cannot change ownership, charge money, reserve funds or create a journal row. Use the scene adapter for gameplay checks. Do not bypass its session and binding validation.

1. Use the single recovered journal on its host game thread. Validate the connected buyer, exact door, active binding, approved price and enabled Characters and Property modules. Call `RpConfig.EnsureLoaded()` before reading `RpConfig.Current.MaxProperties`. Deny unavailable settings. Supply the stable account and limit from trusted host state.
2. Require the current snapshot of an existing vacant title. A sold or explicitly provisioned title is vacant. Missing records, world titles, owned titles and snapshots from an earlier replay fail. `CanAcquire(snapshot, account, maxProperties)` only previews eligibility. Another request can win before reservation.
3. Call `ReserveAcquisition(snapshot, account, maxProperties, session)` on the same thread with the original session GUID. Omitting the session gives a capacity-only handle that cannot commit. It repeats the check and returns null on rejection. A successful handle holds the map and group across all its doors. Even the same buyer cannot reserve it twice. Keep the handle private and use `using` or `finally` to guarantee disposal.
4. After any delay, return to the host thread and verify the original session, account, target, binding instance, price and settings again. Call `handle.IsCurrent(observedSnapshot, account, currentMaxProperties)` with the newly resolved snapshot. This checks the exact original snapshot, current handle and capacity including this claim once. A second `CanAcquire` would reject the occupied key. A failed check ends the request. Dispose the handle immediately.
5. Dispose on every exit, including disconnect, timeout, exceptions, disabled modules and scene teardown. Releasing twice is safe. A delayed release cannot cancel a newer holder. There is no automatic timeout or disconnect listener in the journal. A leaked handle blocks the key and consumes capacity until disposal or recovery.

### Capacity and recovery

Count one slot per currently owned group across the entire recovered ledger, including absent maps and orphaned groups. Co-owner grants cost no slots. Add one per pending acquisition by this account. For example, with a cap of two, one orphaned title and one pending claim fill the account. A second buyer can still reserve another vacant group. Lowering the cap to one makes the first claim fail revalidation without removing the existing title. A zero cap prevents all new claims. Revalidation does not cancel a handle by itself.

Recovery clears pending claims before reading rows, even if replay fails. A failed journal write makes all checks unavailable until recovery. Restart restores only durable titles. Discard every old handle, resolve again and require a new request. A binding refresh alone does not clear claims. Never infer a successful purchase or a refund from a missing reservation.

## Title commit and recovery

Only the internal journal supports this step. Keep player sales disabled. A title receipt proves a historical title assignment. It proves neither current ownership nor payment. Trusted initialization and transfers remain separate low-level operations without acquisition cap checks.

A future coordinator must durably associate a unique nonempty GUID with the exact buyer, canonical key, vacant revision, agreed price and payment intent before attempting the title write. Keep the GUID stable across retries. The title journal records only the title side. The coordinator must enforce price and payment identity separately. There is no cross-journal atomic commit here.

```csharp
// Trusted host only. Use the original approved request and session.
var request = new PropertyAcquisition(transactionId, observed.Key, observed.Revision, buyer);
var prior = journal.AcquisitionStatus(request);
if (prior != AcquisitionResult.Missing) return prior;
using var claim = journal.ReserveAcquisition(observed, buyer, currentLimit, session);
if (claim is null) return AcquisitionResult.Rejected;
return journal.CommitAcquisition(request, claim, authorizedLimit);
```

Pass a synchronous `Func<int>` for `authorizedLimit`. It runs inside the single writer guard immediately before creating the row. Return zero on any failed check. Revalidate the original connection, account, eligibility, settings, target, group, price and transaction intent. Return the current `MaxProperties` on success. Do not reenter the writer. The journal resolves the captured session, checks the exact pending handle and counts titles and other reservations again. A matched write attempt consumes the handle even on failure. Always dispose it, including on early rejection or replay.

| Result | Coordinator action |
| --- | --- |
| `Missing` | Status lookup found no receipt in the recovered history. Verify storage continuity and the original intent before considering a new authorized attempt. |
| `Committed` | A single row assigned the title, advanced one revision, cleared grants and recorded the receipt. Record the outcome against the same intent. |
| `AlreadyCommitted` | Exact historical match. Reconcile the original intent once. Never grant again or infer present access. |
| `Conflict` | The GUID already identifies another buyer, key or vacant revision. Stop and investigate. |
| `Rejected` | Invalid request or failed authorization. No new row from this attempt. |
| `Unavailable` | Writer busy or history unavailable. Stop dependent work until a reliable status lookup is possible. |

On an uncertain write, preserve the original request, stop dependent actions and recover the complete journal. Query `AcquisitionStatus` before reserving again. An exact hit remains valid after the buyer leaves, settings change or the title changes hands. Check current rights separately. A missing receipt after a storage rollback or missing mount is inconclusive. Reconcile independent records before deciding whether to retry. Never create a replacement GUID, debit again or issue an automatic refund based on a timeout.

### QA reproduction

- Start with a version 1 owner and sell to vacancy. Compete for that revision with two sessions. Only the holder may commit. Lower the cap, disconnect or cancel during validation and expect no new row.
- Drop the acknowledgement after creating an acquisition row. Expect unavailable status until recovery, then one receipt and one owner revision. Transfer to a third account and retry the original transaction while disconnected with a zero cap. Expect `AlreadyCommitted` and unchanged bytes and owner.
- Sell again and reuse the old GUID with the new vacancy revision. Expect `Conflict`. A new authorized request requires its own GUID. Replay mixed versions from a backup. A duplicated GUID, invalid version or corrupt row must block publication of all titles and receipts.

## Historical acquisition export for CORE-36

Use the existing single `PropertyJournal` writer on the host game thread. The Property module returns its own immutable `PropertyAcquisition` values. The coordinator maps them into the [whole-installation recovery plan](../Economy/PropertyPayments.md#whole-installation-recovery-plan). No payment or ownership action follows from export.

1. Stop concurrent writes and verify the installation, data mounts, backup manifest and continuity of the intent, title and funds histories. Recover all three sources. Generate one fresh nonempty boundary GUID for this collection attempt. Retain each source's generation before collecting any exports.
2. Read the title writer's `CurrentGeneration` and use its `LogicalCount`. Every validated version 2 acquisition contributes one, including transactions on absent maps and groups. Acknowledged acquisitions advance the count. Provisioning, grants, sales and ordinary transfers contribute zero. A second acquisition after resale contributes another receipt. Keep the original buyer and preceding vacant revision even after later changes.
3. Map every exported row exactly once. Do not filter by current owner, listing, map, connected account or known intent. The coordinator supplies the verified intent and funds snapshots under the same boundary. If any source is missing or a capture throws, discard the attempt and keep dependent operations paused.

```csharp
// Coordinator-side example. Retain titleWriter and the other original writers.
var titleGeneration = titleWriter.CurrentGeneration;
if (titleGeneration is null) return;
var receipts = titleWriter.CaptureAcquisitions(titleGeneration);
if (receipts is null) return;

var titles = PropertyRecoverySnapshot<PropertyTitleReceipt>.Capture(
    boundary, titleGeneration.LogicalCount,
    receipts.Select(r => new PropertyTitleReceipt(
        r.TransactionId, r.Buyer, r.Key.MapId, r.Key.GroupId, r.VacantRevision)));

// Collect the verified intent and funds snapshots under the same exclusive boundary.
var plan = PropertyRecoveryPlan.Build(intents, titles, funds);
if (plan.BlocksAll || plan.Boundary != boundary || !titleWriter.IsCurrent(titleGeneration))
    return;
// Also recheck the other writers and storage boundary before using the plan.
```

Retain exclusive control through the final check and honor every account and group block. If a writer was replaced, discard the plan even if its old instance is still readable. A generation is private to one in-memory writer. It cannot detect an external edit, a replaced mount or an older backup.

### Availability and retry

A successful empty capture returns a read-only list of length zero. Null signals unavailable evidence. Cold, busy, failed or count-inconsistent writers cannot export. A null, foreign or stale generation also fails. Never substitute an empty list or derive the expected count from the exported rows. Compare receipts by transaction ID without relying on enumeration order.

Every successful replay replaces the generation, including identical bytes. Every acknowledged append replaces it, even with an unchanged receipt count. A rejected request, exact retry or grant that changes nothing preserves it once the writer is idle. A storage failure invalidates the generation until complete recovery. Detached lists remain readable but cannot establish current evidence by themselves.

### Isolated export evidence · PROP-51–53

The same 512 local files held 128 groups with initialization, sale, acquisition and transfer. Both optimized .NET 11 binaries read 512 files per replay. Three interleaved runs per binary used four warmups and 15 timed replays each. Median replay times in milliseconds were 55.478, 53.254 and 55.335 before, then 52.711, 51.607 and 57.953 with export support. The ranges overlap.

There was no earlier complete title export. The new 128-receipt copy read zero additional files and allocated 6,192 bytes per call. Median microseconds per capture were 2.221, 2.245 and 3.835 across the three runs. Each used four warmup batches and nine timed batches of 200. These measurements exclude coordinator mapping, planning, engine storage and live frame cost.

For QA, acquire, sell and reacquire a group, transfer it and replay a backup with another map absent. Check that all original receipts survive. Try a second writer with equal count, identical replay, grant-only append, capture inside authorization and storage callbacks, failed recovery and lost acknowledgement. Expect stale or busy captures to fail. Drop one row during coordinator mapping and expect the plan to block all. With verified empty intent and funds evidence, every title-only receipt must remain an orphan that blocks its original buyer and group.

## Journal mutations and limits

Ordinary scene lookup never initializes, sells or transfers a title. Trusted provisioning must coordinate with the single writer. A null initial owner creates a protected world title. The lower-level journal requires the exact current snapshot for subsequent changes. Never reconstruct a snapshot from a client payload.

`Transfer` takes a stable destination account. It does not establish consent, verify the destination exists, or debit a balance. `Sell` has no payout. Neither operation updates a profile, inventory, price or the physical lock. Vacant titles cannot be initialized again. No resale, purchase, refund, cross-journal atomic commit or automatic grant restoration is implemented. Keep commercial actions disconnected until an approved durable transaction protocol exists.

## Journal format and failures

All three versions use `FileSystem.Data/drn_property/titles/` with one create-only file per change across all maps. Filenames start at `0000000000000000001.json` and increment globally. Keep unrelated files and backups outside this directory. Each file contains a canonical JSON `Data` row and its SHA-256 `Digest`. The row holds version, sequence, previous digest, map ID, group ID, revision, owner, world flag and grants sorted by account then action. Hashes are JSON base64 byte arrays. Preserve integer account IDs exactly. The first previous digest is empty.

Version 1 remains byte-compatible for owner and world initialization, grants, transfers and sales. Only version 2 can advance a vacant group to a positive owner with no grants. Its Data row adds a nonempty `TransactionId` GUID after the grants, covered by the digest. The receipt uses that ID, the map and group, the new owner and the preceding revision. IDs must be unique across the whole history. Recovery reconstructs all receipts in memory, even for transferred or orphaned titles.

Version 3 uses the same fields as version 1 and identifies only an initial vacancy. Revision must be 1, owner null, world false, grants empty and transaction ID absent. The key must have no earlier history. A sale still uses version 1. Subsequent acquisition uses version 2 and retains all receipt checks.

Existing rows remain unchanged. Readers limited to version 1 reject version 2, and earlier readers reject version 3. Before the first use of either new format, verify a full backup. Keep a reader compatible with every version present. Never downgrade against mixed history or remove rows to fit an older reader. Reconcile all later titles and transactions before restoring an older backup.

The writer flushes, closes and reads back the exact bytes before exposing a change. An I/O failure may leave a complete row despite a missing acknowledgement. Stop mutations and recover before deciding whether any retry is appropriate. Never overwrite an existing sequence. Recovery validates the whole directory before publishing any title. Invalid JSON, unexpected files, missing middle rows, changed bytes, invalid grants, skipped revisions or illegal title transitions block the entire journal.

A running instance detects a history shorter than its known position. A fresh process cannot distinguish removal of a complete suffix or the entire directory from a legitimately shorter or empty history. The chain checks consistency and does not authenticate the writer. Protect server storage and keep independent backups. Readback alone cannot guarantee survival of a power loss.

### Isolated replay evidence for PROP-38

The before and after binaries used optimized .NET 11 against the same 512 local files. Each of 128 groups had owner initialization, sale, acquisition and transfer. Each process ran four warmups and 15 measured recoveries. The three interleaved runs per binary gave these results.

| Reader | Reads per replay | Run medians in ms | Median of run medians in ms |
| --- | --- | --- | --- |
| Before provisioning | 512 | 50.607, 42.424, 43.244 | 43.244 |
| With provisioning | 512 | 51.403, 40.821, 54.837 | 51.403 |

The observed median rose by 8.159 ms with overlapping run ranges. A separate 512-file history using provisioning, acquisition, grant and transfer read 512 files in a median 34.449 ms over 15 warm recoveries. That history differs from the comparison above. Engine storage and dedicated frame impact remain unmeasured.

For QA, capture two observations for one key. Write once and verify the second fails. Repeat after an unrelated append and a replay. Simulate a lost acknowledgement and restore a backup containing a provisioned vacancy followed by acquisition and transfer. Expect one original receipt, the transferred owner and no second vacancy. Reject a duplicate first row even with a recomputed digest.

## Migration and missing catalog entries

- Before a first deployment or upgrade, stop all writers and back up the complete data directory. Keep the prior server version and catalog alongside the backup. Confirm the expected directory is mounted before accepting an empty history.
- Earlier memory-only policies have no durable title files to import. Reconcile ownership against trusted records. In a staging installation, provision approved titles once, then replay authorized co-owner grants through the policy. Verify account IDs, revisions and rights after recovery before switching over. There is no automatic legacy importer.
- Recovery is independent of mounted content. Preserve rows for absent maps and groups, leave them unbound and deny interaction until the exact approved pair resolves again. Never transfer rights by matching door labels, locations or a reused display name. Renamed IDs require an explicit migration review.
- If recovery fails, preserve the failed directory separately, stop all writers, and verify a complete backup in isolation. Reconcile any missing later changes before restoring service. Do not delete the last row, renumber files, reformat JSON or combine histories. Unknown versions require a compatible reader or an approved offline migration.

For a release check, recover two maps with the same group ID, revoke an offline account on one map, transfer the other, then restart with one map missing. The revoked right must stay absent, the transfer must retain no old grants, and the missing map's history must survive unchanged.
