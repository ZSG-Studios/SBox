# Approving custom jobs

## From a generated job to a private approval

1. **Author.** Run the [Town Archivist walkthrough](JobPack.md#start-with-an-empty-workspace) from the game root. Keep the same PowerShell session. The generated `$folder` contains the `local.elmbridge_jobs` manifest and one public definition. Its stable key is `elmbridge.archivist`. Use that key for approval even if the display name changes.
2. **Operator.** Review the source and exact definition. For this offline exercise, model a server with no other custom jobs. Create a private sibling of the pack for the previous policy and a one-seat proposal. Keep both files outside the addon, its `Assets` directory and its manifest.

```powershell
$definition = Join-Path $folder 'Assets/elmbridge_jobs/jobs/job_archivist.drnjob'
$privateDir = Join-Path $workspace 'operator'
New-Item -ItemType Directory -Path $privateDir -ErrorAction Stop | Out-Null
$before = Join-Path $privateDir 'before.json'
$candidate = Join-Path $privateDir 'job-approvals.json'
'{}' | Set-Content -LiteralPath $before -Encoding utf8
'{"elmbridge.archivist":{"MaxOccupants":1}}' | Set-Content -LiteralPath $candidate -Encoding utf8
```

These are disposable copies on this PC. Only the operator controls the host file at `darkrp/job-approvals.json` under server DATA. For an existing policy, preserve unrelated rules. The one-job example would replace them if used as a complete policy.

### Compare and roll back

Run the [operator comparison](../Configuration/README.md#compare-private-job-approvals-offline) on the explicit inputs. The first call proposes approval. The second reverses the policy change while the definition is present. The third models removing the definition too soon.

```powershell
$compare = './Docs/Configuration/Compare-JobApprovals.ps1'
& $compare -Before $before -Candidate $candidate -Definitions @($definition) | Format-List
& $compare -Before $candidate -Candidate $before -Definitions @($definition) | Format-List
& $compare -Before $candidate -Candidate $candidate -Definitions @() | Format-List
```

| Case | Defined | Before → Candidate | MissingDefinition |
| --- | --- | --- | --- |
| Propose one seat | True | Unlisted → Approved, MaxOccupants 1 | False |
| Restore the empty policy | True | Approved → Unlisted | False |
| Keep the rule without its definition | False | Approved → Approved | True |

The last row blocks a safe refresh even though `Changed` is false. The comparison reads files only. It cannot establish mounted content, apply policy or admit a player. Finish the exercise by discarding the disposable workspace.

For a future host rollback, restore the previous policy with its matching definitions available. To retire the Archivist, remove its key while the pack is still present and verify a successful `rp_jobs_refresh` before unloading. Refresh again after removal. If either refresh fails, stop and reconcile the files with the last successful snapshot. Deleting the file or leaving a disabled rule behind cannot safely retire a missing definition.

## Host refresh

Verify each pack’s source and mount it before enabling its jobs. An ID alone cannot identify the author. Use the [operator example](../Configuration/job-approvals.example.json) in `FileSystem.Data` at `darkrp/job-approvals.json` to approve the Harbor clerk with a limit of two. Keep approval files outside public packs.

```json
{
  "harbor.dock_clerk": { "MaxOccupants": 2 }
}
```

Dedicated startup and the host command `rp_jobs_refresh` validate mounted and compiled definitions before applying the operator file. A rule may instead specify `{ "Enabled": false }`. Even disabled entries require matching definitions. Unlisted jobs, disabled jobs and built-in roles never pass the custom job lookup.

A missing file on first load approves nothing. After a file has loaded in that scene, deleting it fails refresh. Use `{}` to clear all approvals. A discovery failure, invalid rule or missing definition keeps both prior snapshots. A newly loaded scene cannot use an old scene’s approvals. Verify the refresh result before relying on changed limits or removing a pack.

## Approval continuity

The dedicated host tracks each optional job's uninterrupted approval within its scene catalog. A successful refresh keeps the same approval while the ID stays approved under the same provider, including changes to its label or seat limit. A rejected refresh leaves the last successful policy in effect. Disposing a compiled registration still closes that provider immediately.

A successful removal or disable ends the approval. Reapproving the same ID, replacing the catalog or switching compiled registrations creates a fresh approval. This applies even when both refreshes finish before the next reconciliation. The old occupant loses the seat and salary eligibility. Wait for reconciliation to Citizen before reapplying through the current rules.

For mounted data, the host cannot infer an author change from identical IDs. Withdraw approval and verify a successful refresh before exchanging packs. A missing definition with its approval still listed can fail refresh and leave the old job eligible.

Internally, `JobCatalogStartup.ApprovalIdentity(scene, id)` returns an opaque server reference for an available optional job. The host compares a non-null admission reference by identity. A missing reference cannot establish continuity. Addons use the public queries below and keep reference values out of saves and network messages. A successful refresh during a veto invalidates that admission attempt even when existing occupants retain continuity.

## Which job query to use

Approval for a compiled job belongs to the registration present at refresh. Disposing it immediately removes the job from fresh approved queries and blocks admission, even during a veto callback. Existing metadata snapshots can still show its name. Registering identical metadata creates a new handle. Restore required rules and run `rp_jobs_refresh` successfully before reopening. A failed refresh cannot transfer the old approval. Mounted jobs retain their last successful snapshot on refresh failure.

For [map-authored job spawn points](JobSpawns.md), supply the current approved IDs after a successful refresh. Point discovery grants no admission.

Use the canonical string ID when comparing jobs across these APIs. The shared enum covers built-ins only.

| Question | Call in `DarkRPNext.Api` | Result |
| --- | --- | --- |
| Which built-ins appear in the menu? | `Rp.Jobs.GetAll()` | Built-in `JobInfo` records in menu order, with enum IDs. |
| What is the canonical ID of a built-in? | `Rp.Jobs.GetCanonicalId(info.Id)` | `JobId.Citizen` maps to `drn.citizen`, `JobId.Courier` to `drn.courier`. An unknown enum value returns null. |
| Is this built-in available on the current host? | `Rp.Jobs.IsBuiltInAvailable(scene, info.Id)` | Server-only boolean for the current scene and policy. No actor check. |
| Which optional jobs has this host approved? | `Rp.Server.GetApprovedJobs(scene)` | A detached, read-only list of `AddonJob` values in ordinal ID order. No built-ins, disabled or unlisted definitions. |
| How many seats are occupied in an approved optional job? | `Rp.Jobs.TryGetOccupancy(scene, id, out var occupied, out var maxOccupants)` | Current count and approved limit. Failure clears both outputs to zero. |
| What is the current job of this player? | `Rp.Jobs.TryGetCurrent(actor, out var id)` | On success, the ready session’s canonical built-in or approved optional ID. |

The first two queries are shared. The remaining queries are server-only. For example, with Harbor mounted and approved, the optional list includes `harbor.dock_clerk`. A clerk’s current ID matches that entry exactly. A Citizen’s ID belongs to the built-in list after conversion. Do not manufacture a string from an enum name or compare display names.

The optional list is empty when the scene is unavailable, Jobs is disabled or no optional definition is approved. A full or vetoed job can still appear. `AddonJobCatalog.Current` contains discovered metadata, including definitions the operator has left unapproved. Refresh the view after a scene or policy change. A retained list never updates itself or reserves a seat.

### Read Elmbridge seat counts

Compile [ElmbridgeSeats.Server.cs](ElmbridgeSeats.Server.cs) with the dedicated game source. After [Elmbridge setup](Elmbridge.md), call `CityExamples.ElmbridgeSeats.Read(scene)` on the host game thread with the current active scene each time the display refreshes. It uses the exact optional ID `elmbridge.archivist` and reads no player details.

| Host state | Display |
| --- | --- |
| Jobs or Characters disabled, approval withdrawn or scene retired | `Unavailable` |
| One approved seat, no occupants | `0/1 — Open` |
| One occupant in the single seat | `1/1 — Full` |
| Two incumbents after the operator lowers the limit from two to one | `2/1 — Over capacity` |

Check the boolean before displaying counts. A failed read gives zeroes. A successful read preserves both incumbents in the count even above the new limit. An opening grants no entitlement and reserves no seat. Another applicant may fill it, and admission rules may still veto the request.

## Built-in host availability

On the dedicated game thread, import `DarkRPNext.Api` in a compiled `.Server.cs` caller. For a server view of available built-ins, filter the shared menu before using the canonical ID.

```csharp
foreach ( var info in Rp.Jobs.GetAll() )
{
    if ( !Rp.Jobs.IsBuiltInAvailable( scene, info.Id ) ) continue;
    var id = Rp.Jobs.GetCanonicalId( info.Id );
    // Use id and info.Name for this view.
}
```

The query returns false for an unknown enum, a menu, editor, destroyed or stale scene, a missing or mismatched manager, unavailable settings, or disabled Jobs or Characters. With those prerequisites met, Citizen remains the fallback. Courier follows the [built-in policy](../Configuration/BuiltinJobs.md). Its first query can load the policy. An invalid first load leaves Courier unavailable until a successful reload.

After `rp_builtin_jobs_reload`, read availability again. Disabling Courier leaves both entries in `GetAll()` and keeps `drn.courier` as its canonical ID. The host query then returns false for Courier. Optional job approvals use the separate `rp_jobs_refresh` path.

Availability describes a role on this host. It never checks a particular player's readiness, switch interval or eligibility. Use `TryGetCurrent` to read an assignment and let the normal server admission path decide each change.

## Trusted server calls

Use these additional `DarkRPNext.Api.Rp.Server` checks from compiled server code on the active dedicated scene’s game thread.

- `TryGetApprovedJob(scene, jobId, out var job, out var maxOccupants)` reads the exact approved ID while Jobs is enabled. The result is an immutable `AddonJob` with ID and display name, plus the positive operator cap. It does not check the actor or count occupants.
- `TryRegisterJobRule(scene, ruleId, order, denies, out var handle)` installs a scene-local veto. Use a unique lowercase `pack.rule` ID. Keep the handle until unload. On failure leave any job that depends on this rule unapproved.
- `CanEnterJob(scene, actor, jobId, out var denial)` reads current host occupancy via `Rp.Jobs.TryGetOccupancy` and passes that count to the existing policy check. Supply a live server-resolved `Connection` and the exact approved optional ID. Disabled, unavailable and full jobs fail before veto callbacks. An eligible check evaluates the rule chain once. Calling both overloads separately can run a rule twice.
- `CanEnterJob(scene, actor, jobId, occupied, out var denial)` accepts a trusted server count when the admission service already has one. It checks the current connection, Jobs and Characters switches, approval, capacity and compiled vetoes. Negative counts and counts at or above the cap fail.

```csharp
bool passesPolicy = Rp.Server.CanEnterJob(scene, actor, "elmbridge.archivist", out var denial);
```

**Always honor false**, including when `denial` is null. Only a rule veto or exception supplies a `RuleDenial`. Keep rule IDs and fault details on the server. A successful check leaves the seat open and emits no job change.

The coordinator must validate the caller’s ready profile, permissions, session and current occupation. Serialize admission, count occupants on the server and check again immediately before changing the session. The SDK neither reserves capacity nor changes any session, pay or entitlements.

## Example maintenance veto

```csharp
using DarkRPNext.Api;

// Hold this registration while Harbor is closed for maintenance.
if ( !Rp.Server.TryRegisterJobRule( scene, "harbor.maintenance", 10,
    request => request.JobId == "harbor.dock_clerk", out var handle ) )
    return;
// Keep handle with the module. Dispose it when maintenance ends.
```

The immutable `JobAdmission` context carries `Account`, `JobId`, `Occupied` and `MaxOccupants`. Lower order runs first, then ordinal rule ID. True vetoes, false continues. Exceptions veto with `Faulted` set. Use synchronous predicates without side effects. A disconnect, successful catalog refresh or scene replacement during a callback invalidates the decision. Rule changes take effect on the next evaluation.

## Unload and recovery

1. If the job has an [agenda](JobAgendas.md), revoke its separate wording review, reload and remove the brief first. Remove the job’s approval entry while the definition and any required vetoes are still present. Refresh and verify that lookup fails. If refresh fails, stop the unload and resolve the error. The previous approval may still admit players.
2. Let the session owner handle existing occupants. Dispose the module’s rule handles and compiled metadata registration, or unmount the pack. Refresh again to retire the metadata.
3. Register required rules again before restoring approval. Scene teardown drops the scene’s rules. Compiled metadata registrations persist in the process until disposed. Repeated disposal of an old handle cannot remove a replacement.

For a rollback check, change the clerk’s display name and reference a missing ID in the approvals file. Refresh should fail while lookup still returns the prior name and cap. Restore matching inputs and refresh successfully. Then test the veto with one occupied slot, dispose it and retry. Two occupied slots must still block the clerk. Repeat on a dedicated host with independent clients before claiming live support.

### Harbor stage rollback

Both [local staging modes](ReleaseChecklist.md#private-local-preflight) include the same `local.harbor_jobs` project. Compare the manifest and `harbor/jobs/dock_clerk.drnjob` hashes in each report. Use one provider at a time. If discovery sees both copies, the repeated ID rejects the candidate. An older scan also fails if its scene or catalog owner changes, or a newer refresh succeeds during enumeration. Wait for the intended mounts to settle and refresh again.

For dedicated verification, record the actual parent and Harbor package revisions and use two clean clients with distinct ready accounts. Test the veto while a seat is free, then remove the veto and verify selection. Withdraw approval before removing the provider. Check that the listing disappears and existing occupants return to Citizen. Restore the previous verified pack alone, re-register the veto, restore approval and refresh. Confirm the veto still blocks selection after repeated disposal of the old handle. Repeat after reconnect and scene replacement. Matching local input hashes alone cannot establish package delivery or unload timing.

For a compiled scene system, one-seat approval file and two-player verification steps, see [Proofreader job and maintenance veto](PressJobs.md).
