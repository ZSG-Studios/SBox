# Trusted builders

Each host scene owns one `PropProtection.TrustedBuilders` ledger. Trusted server code can explicitly grant or revoke access via `DarkRPNext.Api.Rp.Props`. There is no player command, grant RPC or automatic grant. The inspector's existing per-object sharing menu continues to manage only individual shares.

## Scope and lifetime

A grant runs from one connected owner's account to one other connected account. It covers that owner's eligible builder props in this scene, including future eligible spawns during the grant. Both original connections and session IDs must still match. A recipient can grant rights over their own builds only. Trust never propagates from one account through another.

| Action | Trusted builder decision |
| --- | --- |
| `AxisLocks` | Requires an explicit axis-lock grant |
| `Collisions` | Requires an independent collision grant |
| `Edit`, `Delete`, `Duplicate`, unknown or future actions | Always deny |

Call these compiled methods on the host game thread in the active scene. All return false on clients. The calling code must supply the authenticated connection directly. Never take an owner identity from a player payload. Staff have no override to manage another owner's grants.

- `Rp.Props.GrantTrustedBuilder(caller, recipient, action)` returns true for a grant or renewal. It derives the owner from the authenticated caller. Resolve the recipient on the host. Reject self-grants, ambiguous or offline accounts and stale sessions. Require an explicit owner decision before creating or renewing a grant.
- Each owner uses a separate `PropShares` ledger. Both actions share one recipient slot. The owner-wide limit uses `MaxPropRecipients` (0–64, default 8), independent of each object's existing share list. Zero disables new grants. On refresh a reduced cap keeps the oldest active recipients. Removed grants do not return when the cap increases.
- `PropShareSeconds` (1–86,400, default 600) sets the lifetime at grant or renewal. Each action expires at its own exclusive deadline on the host real-time clock. Renewal starts from now. Changing the duration leaves existing deadlines intact. Expiry and cap changes are applied when the owner's ledger is checked or granted. A nonfinite, negative or regressed time denies access.
- `Rp.Props.RevokeTrustedBuilder(caller, recipientAccount, action)` returns true on removal of a stored right by recipient Steam ID. `Rp.Props.RevokeAllTrustedBuilders(caller)` returns true when it removes an owner ledger, even an empty one. It clears the caller's outgoing trusted grants. Both require the original active owner session and remain usable when settings or time are unavailable. Per-object shares are independent. To withdraw both sources, revoke both.
- `OnPlayerLeft` invokes `Disconnect` before settings, grace and same-account checks. It removes incoming and outgoing rights for the exact session. A late callback cannot remove a replacement session's rights. Stale sessions are also discarded when detected during checks or replacement.
- `PropProtection.Dispose` clears the ledger before base disposal. A temporarily disabled module denies grant and use but does not erase the ledger by itself. A new instance starts empty. There is no storage or reconnect restoration.

## Composition at the mutation boundary

1. Validate the original host caller and live profile, module and tool gates, rate and quota checks, target trace, reach and tool-specific constraints. Keep all existing hard denials. An owner-wide grant supplies only a permission decision.
2. Derive the precise action and complete target set from host state. Pass the primary target and every additional affected endpoint together to `Rp.Props.Can(caller, target, action, related)`. Reject missing or unresolved endpoints. Do not split a single operation into separately authorized calls.
3. The policy resolves the owner's ledger from the target, requires a direct active grant and checks the spawn ledger for that same owner. It reuses `EligibleBuilds` to validate complete hierarchies, incoming and outgoing manual links, joints and their transitive connections. A paid member, player, world object, terrain, map instance, property marker, untracked attachment, missing ownership, destroyed target or different owner vetoes the affected build. Purchased objects must already be marked through `Rp.Props.MarkPaid`.
4. Treat this as a separate authorization path for the **whole operation** after common checks. Keep existing owner, per-object share and staff decisions separate. Never fall back to trusted access after an arbitrary tool rejection. Never combine a trusted grant for one endpoint with a different owner's grant, ordinary share or staff authority for another. A trusted denial gives no additional rights.
5. Repeat the full decision immediately before mutation and after any delay or target change. The connected-build check scans scene links. Profile it on a populated dedicated host before enabling frequent calls.

## Native callers and cost

With protection enabled, `Code/Components/Ownable.cs` routes `CanInspectAction` into `Rp.Props.Can`. In `Code/GameLoop/GameManager.ContextMenu.cs`, both host RPCs reject invalid and proxy targets and pass `Rpc.Caller` before mutation. `SetAxisLocks` changes rigidbody and model physics locks under the target. `SetCollisions` updates the target's collision tags. Links can veto delegated access without becoming mutation targets. Delete uses its own action and cannot use trust. General access uses Edit. Disabled protection keeps the existing native fallback. No native source changes were needed.

The original PROP-56 measurements used isolated .NET 11 Release with tiering off, using scene doubles and three accounts. Each row uses one owner's linear chain of spawned roots with incoming manual links. The mixed case adds one foreign root at the far end. Each column shows median microseconds per axis-lock decision and allocated bytes per call over nine batches after 30 warmups. Batches used 16 calls for graph checks and 1,024 for direct and ungranted calls.

| Roots | Direct owner | Ungranted | Trusted | Mixed veto |
| --- | --- | --- | --- | --- |
| 32 | 0.819 / 696 | 0.546 / 496 | 55.075 / 40,888 | 63.569 / 41,136 |
| 128 | 0.741 / 696 | 0.520 / 496 | 170.050 / 165,848 | 162.037 / 166,096 |
| 512 | 0.461 / 696 | 0.493 / 496 | 649.100 / 680,408 | 721.075 / 680,656 |

### PROP-57–59 comparison

The paired runs use the same benchmark above and the same 198-check setup before timing. The baseline was rerun immediately before the traversal changes. Time is in microseconds per call and allocation is in bytes per call. Each cell gives before → after.

| Roots | Trusted time | Trusted bytes | Mixed time | Mixed bytes |
| --- | --- | --- | --- | --- |
| 32 | 72.062 → 37.131 | 40,888 → 20,032 | 76.875 → 36.663 | 41,136 → 20,224 |
| 128 | 223.694 → 181.756 | 165,848 → 77,632 | 187.213 → 149.613 | 166,096 → 77,824 |
| 512 | 742.962 → 629.663 | 680,408 → 308,032 | 727.112 → 612.462 | 680,656 → 308,224 |

At 512 roots, direct owner time was 0.497 → 0.512 and ungranted time was 0.351 → 0.319. Allocations stayed at 696 and 496 bytes respectively. Timing varies across runs. The 55% reduction in repeated trusted allocations excludes initial buffer growth and retained capacity. These simulations cannot predict host frame time.

Each trusted decision rebuilds membership, incoming links, joint edges and vetoes. The scene reuses collection capacity and clears all traversal references in a finally block. A leaf still undergoes all member checks. Disconnect freeze, restoration and cleanup use independent scans. Nested trusted requests fail closed. A ledger change or paid marking during traversal cancels the outer trusted decision, even for an unrelated account. Recheck from scratch on a later request.

The full scan runs only for a matching active grant after direct access fails. Costs grow with the scene and eligible roots, including unrelated objects. Avoid per-frame checks. Repeat on a populated host with joints, disabled components and concurrent inspector requests before adding player-facing grant controls. Validate actual replication, menu reachability and disconnect order with two clients.

## QA cases

| Setup | Expected result |
| --- | --- |
| A grants B axis locks. B tries collisions, general edit, duplicate, delete and an unknown value. | With no other direct rights, only axis locks pass `Rp.Props.Can`. Verify the owner still has both actions. |
| B grants C the same action. C targets A's build. | Denied. B can authorize only B's own eligible props. |
| A grants both actions. Renew one just before expiry, then revoke it. | Each deadline is independent. At the exact deadline the other right has expired. Revoking with an invalid clock still removes the right. |
| Fill the recipient limit, reduce it to zero, check access, then raise it. | New recipients are refused at capacity. Removed grants stay removed. |
| Add a paid child, world attachment, unknown owner, property marker or incoming protected link. | Deny the whole affected build. Repeat with a multi-hop link and a disconnected endpoint. |
| A and C both grant B axis locks. Select both roots together or link them. | Deny even though each isolated root could pass separately. |
| A grants B trusted access. C shares one prop directly with B. Check both targets together in either order. | Each passes separately. The combined request fails. An independent direct share survives revocation of trust. |
| Disconnect either party, reconnect the same account, grant again, then deliver the old leave callback. | Both original directions are cleared. Only fresh rights survive. |
| Add a foreign incoming link after a successful check, then remove it. Repeat with a cycle, duplicate edges and a paid member. | The next decision reflects each change. Vetoes propagate through cycles and disappear after complete detachment. |
| During enumeration, request nested trusted access or inject an exception. Separately revoke, disconnect, mark paid or dispose during enumeration. | Nested access fails without clearing the outer graph. After an exception a fresh scan works. Revocation, departure of a participant, paid marking and disposal cancel the current trusted decision. |
| Revoke during a delayed operation, switch scenes or dispose the policy. | The final check denies access. No rights persist into the next scene. |
