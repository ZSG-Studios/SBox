# Current job in a private staff directory

Compile [StaffDirectory.Server.cs](../../Examples/Addons/Compiled/StaffDirectory.Server.cs) in the same trusted assembly as the server view. Keep both files under server source with the `.Server.cs` suffix. There is no Workshop asset, command, listener or automatic player lookup.

## Read one row

The host view owns viewer authorization and the identity of the player being displayed. Recheck access before each read and delivery, including after a delay. Resolve the subject’s current connection on the server. If viewer access is lost, clear the view and stop sending updates. A job label grants no staff capability.

On the dedicated game thread, use this field in an already authorized row.

```csharp
internal static string JobField( Sandbox.Connection subject ) =>
    CityExamples.StaffDirectory.RenderJob( subject );
```

Replace the entire plain text field with each result. The helper calls `Rp.Jobs.TryGetCurrent` on every read. It stores no connection, approval, job ID or previous label. Discard the row on disconnect or scene change. On reconnect wait for a ready profile and resolve the new connection. No registration handle needs disposal.

| Session state | Expected field |
| --- | --- |
| Built-in `drn.citizen` | `Citizen (drn.citizen)` |
| Built-in `drn.courier` | `Courier (drn.courier)` |
| Approved [Harbor clerk](../../Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob) | `Dock Clerk (harbor.dock_clerk)` |
| Missing, disabled or unapproved optional ID still assigned | `Job unavailable.` |
| Jobs or Characters disabled, stale connection, unavailable session or nonhost | `Job unavailable.` |

Built-in names come from `Rp.Jobs.GetAll()`. Use `Rp.Jobs.GetCanonicalId(info.Id)` to compare a built-in entry with the session ID. Optional names require `Rp.Server.TryGetApprovedJob` in the active scene. For a directory of available definitions, see [built-in and approved job queries](JobAdmission.md#which-job-query-to-use). Never infer a role from a display name, case-folded ID, seat count or a previous snapshot. This read does not test admission, reserve a seat or change the session.

## Release checks

1. With a ready player, switch between Citizen and Courier. Verify the field changes only in the authorized view. Check that an unrelated observer receives nothing.
2. Follow [job admission](JobAdmission.md) for Harbor. Select `rp_job harbor.dock_clerk` and read the row. A rejected approval refresh leaves the previous successful metadata and policy active.
3. Keep Harbor mounted, apply the [disabled entry](../Configuration/job-approvals.disabled.json) and run `rp_jobs_refresh`. Confirm success. The old label must disappear on the next read. While the stale assignment remains, expect the unavailable result. Once the host clears it, the underlying Citizen job may be visible.
4. Revoke viewer access and reconnect the subject. Verify the old view stays cleared. Remove the caller and helper together when retiring the integration. Check client packages for server source exclusion.

The isolated server compile used installed engine assemblies and a temporary session shell. Simulated scene, connection and storage checks ran the actual current-job and approval code. Live delivery, viewer permissions and reconciliation timing still need dedicated host verification.
