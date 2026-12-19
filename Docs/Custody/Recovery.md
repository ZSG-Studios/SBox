# Custody release recovery

[CustodyTransitions](../../Code/Roleplay/Modules/Custody/Server/CustodyTransitions.Server.cs) owns both the timer ledger and [release recovery](../../Code/Roleplay/Modules/Custody/Server/CustodyRecovery.Server.cs) for one dedicated gameplay scene. Use one transitions instance on the host game thread. **Do not create a second recovery ledger or manually reserve, bind or queue entries.** A pending exit means the detention has ended and safe egress still needs confirmation.

## Capacity and ordering

The internal limit of 256 accounts covers reservations, active detentions and pending exits together. Each positive account can occupy only one slot. The slot stays allocated through release or expiry, so a full ledger can expire all timers together. New detentions are rejected at capacity and for any account with outstanding work. The service never evicts another account.

1. Call `transitions.TryAdvance(now, out expired)` before time-sensitive operations at each new [monotonic timestamp](Timers.md#expiry-reporting-order). On failure stop the operation. On success the entire expiry batch is already queued before the first expiry notification, including disconnected accounts. The returned rows are private and need no second enqueue.
2. Verify current authority, policy, sessions and placement before requesting detention. `TryCommitDetention(account, seconds, now, out timer)` reserves capacity before creating the timer and binds its token before notifying observers. Creation failure cancels the reservation. Binding failure rolls back the timer and reservation.
3. Pass the same timestamp to `TryRead(account, now, out timer)` and `TryCommitRelease(account, token, now)`. Manual release requires prior authorization and the current timer token. A successful release queues recovery before notifying observers. At the deadline automatic expiry wins. Never accept a client-supplied token.
4. During notification, nested transition calls are denied. Recheck the scene, target and pending state after callbacks. Never infer pending status from an observer notification. A missing reservation during queueing logs a warning and leaves the timer ended. Stop new admissions and reconcile that account through the host's recovery procedure if this invariant fails.

## Destination lookup

The private [TryRecoveryDestination](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyExit.Server.cs) query takes the current target connection and returns one candidate transform. It checks the exact ready session, positive account and active launch map. The caller must check pending recovery separately. No staff action or new detention is necessary.

The query tries active Release points in ordinal point ID order, skipping blocked points. It applies the public fallback's 128-unit exclusion to the authored release position and grounded feet. Both must be **more than 128 world units** from every active Detention marker. Place primary exits accordingly. If no primary exit qualifies, the query tries the [independent public fallback](Placement.md#set-up-independent-public-exits). A missing or invalid custody catalog, replaced map, changed catalog or stale connection invalidates the request. A false result leaves the output at default. Never use that transform.

The query neither reserves a location nor moves a player. Revalidate the player, pending token, scene and clearance before using a result. A current connection may have a ready profile before a live player exists. The lifecycle owner must still check the entity and its ownership before movement.

## Retry and teardown

After a commit, join, respawn or retry, verify the current account and call `transitions.TryGetPendingRecovery(account, out var token)`. A false result can mean that transitions are unavailable. Keep tokens private. Pending work stores only the account and timer token, survives disconnect and requires a fresh [safe placement](Placement.md#release-and-fallback-obligations) on return.

Only call `transitions.TryCompleteRecovery(account, token)` after confirming safe egress for the same player and pending token. It frees exactly that slot once. An unavailable destination leaves work pending and restrictions lifted. A stale completion cannot clear a replacement term. Never restart a timer to wait for a safe exit.

Dispose the transitions instance on scene teardown. This closes both internal services. A new scene starts empty. Keep the instance through reconnects, policy reloads and temporary placement failures.

## Host-controlled recovery attempt

[TryRecoverCustodyExit](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyRecovery.Server.cs) is a private method with no gameplay hook or command. Pass the current scene's transitions instance and the exact target connection. It reads the pending token itself. The lifecycle owner must serialize attempts and avoid reentry from movement callbacks.

**Remote activation remains blocked.** The game spawns players with `NetworkSpawn(owner)`. A remote-owned player normally appears as a proxy on the dedicated host. Engine proxy transform writes do not author position snapshots, interpolation resets do not propagate from a proxy, and rigidbody velocity reads reflect networked state. The method returns false for a proxy without moving it or consuming the pending token. Retrying without a change in simulation authority cannot resolve that case. Any remote movement and arrival confirmation path requires separate approval before activation.

For a host-controlled actor the method requires a living active player with current owner data, controller and valid physics body. It rechecks the original session, account, actor, map and token across placement and movement. It updates world position and clears transform interpolation, preserving facing. Both the player and its physical body must be within 0.01 world units of the destination. The method clears controller wish and ground velocity and rigidbody linear and angular velocity. It verifies arrival and zero velocities before calling `TryCompleteRecovery` once. The caller must not complete the token a second time.

False can occur after a partially applied move. Do not assume the original position was restored. Reacquire the current player and pending token before retrying. A changed token belongs to a different recovery. Never restore a prior detention or move a replacement player to compensate for a failed attempt.

## Remote movement options under INT-51

Keep gameplay disconnected and ownership unchanged. The coordinator accepted proxy rejection with pending recovery retained. Two future paths need separate review.

- **Owner-applied move.** The host could select a fresh safe exit and send a private instruction only to the current simulation owner. Use an opaque attempt ID and keep the recovery token server-side. An acknowledgement can prompt another observation. It cannot authorize completion.
- **Observed voluntary egress.** If a clear public route is available, the owner could walk to a host-selected exit using normal movement. This avoids a forced position write. It cannot resolve a physically trapped player, who still needs a verified independent route or operator assistance.

For either option the host must independently establish arrival from authoritative observations. Bind the attempt to the same connection object, account, session, live actor, owner data, map generation, pending token and validated exit. Recheck the exit against current geometry and detention exclusions, accounting for the arriving player's own hull without ignoring other occupants. Confirm stable arrival across physics and replication updates. An acknowledgement or unverified client-authored transform alone is insufficient. If the host cannot establish these facts, keep recovery pending. Discard stale attempts and reselect after any replacement or map change.

## Dedicated verification before activation

1. Use an isolated dedicated scene with a target and independent observer. Exercise manual release and automatic expiry separately. Record simulation ownership, server position, body position and velocity, then compare both clients after several physics and network updates. Keep tokens and account identifiers out of logs.
2. Confirm the current proxy path refuses the move and retains pending recovery. For a supported authoritative player, verify a single arrival with no interpolation through walls, carry-over velocity, snapback or second completion. Verify that the player can walk out.
3. Block every primary and public exit. Expect no position change and pending work retained. Clear one public exit, retry with a fresh lookup and check arrival there.
4. Disconnect or replace the player, owner data or session during lookup and movement. A previous attempt must never complete a replacement token. Reconnect, verify the current pending entry and retry independently.
5. Repeat after scene teardown, a changed launch map and interrupted physics updates. Reject stale state. Confirm disabled or missing geometry never extends custody.

## Verification

A temporary Civic simulation passed 15 checks with a simulated host-controlled body. Cases included unreachable exits, proxy refusal, death, session and owner replacement, deflected arrival, physical position mismatch, token replacement, callback failure and a successful retry with cleared velocities. It did not exercise real physics or networking.

An isolated run exercised 22 destination lookups using the actual placement helpers and simulated scene and physics data. It covered primary and secondary exits, missing and occupied destinations, detention overlap, same-ID connection and session replacement, disconnect, map replacement during both lookup paths, teardown and successful retry.

A temporary .NET simulation using the real timer ledger and recovery service passed 43 assertions. All 256 accounts expired together and entered pending recovery without requiring another slot. Replaying the batch in reverse left the same 256 pairs. Completing one account admitted one new reservation. Other cases covered manual release, exact completion, stale handles, duplicate tokens, account lookup after reconnect, disposal with all three stages occupied and independent scene instances. Live lifecycle sequencing and player egress require separate integration verification.
