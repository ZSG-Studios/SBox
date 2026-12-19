# Job spawn markers

A marker describes a candidate position and facing. The [dedicated spawn path](../Architecture.md#job-spawn-markers) checks the current job, clearance and grounding when JobSpawns, Jobs and Characters are enabled. If no point is usable, ordinary spawn selection applies. A job change alone does not move the player.

## Place points on the map

1. The [Harbor pack](../../Examples/Addons/Harbor) supplies the job label only. Place points beneath the reviewed launch map’s `MapInstance` object. The runtime scans this entire root. Keep player-created objects outside its hierarchy. Place points at foot height on level ground with space for a standing player.
2. Create a child object at the intended world position and rotate it to the desired facing. Add **DarkRP Next → Job Spawn Marker**. Enable the object, marker and ancestors.
3. Set `JobId` to `harbor.dock_clerk` and `PointId` to `harbor.pier_east`. For another clerk point, use a separate object and a different stable ID such as `harbor.pier_west`. Keep each point ID stable when moving or renaming the object.

Both fields follow the [canonical ID rules](README.md#canonical-addon-ids). Use one active marker per object and unique active point IDs across the entire root, including other jobs. The scan includes the root itself and its descendants. Disabled points are omitted.

## Check serialized Elmbridge markers offline

Run the [Town Archivist generator](JobPack.md#start-with-an-empty-workspace) in a new disposable workspace. Stay in that PowerShell session at the game root. This small JSON sample exercises the [scene inspector](../Configuration/Inspect-JobSpawnScene.ps1) only. Never install it as a map.

```powershell
$sceneFile = Join-Path $workspace 'archive.scene'
@'
{"GameObjects":[{"Name":"Archive","Components":[
  {"__type":"Sandbox.MapInstance","UseMapFromLaunch":true,"MapName":"local.archive"}
],"Children":[{"Name":"Desk","Components":[
  {"__type":"DarkRPNext.JobSpawnMarker","JobId":"elmbridge.archivist","PointId":"elmbridge.desk"}
]}]}]}
'@ | Out-File -LiteralPath $sceneFile -Encoding utf8NoBOM -NoClobber

$report = './Docs/Addons/Get-JobMarkerReport.ps1'
$project = Join-Path $folder 'elmbridge_jobs.sbproj'
& $report -Scene $sceneFile -Project $project
```

Expect `elmbridge.desk` to match `elmbridge.archivist` in `elmbridge_jobs.sbproj`. [Get-JobMarkerReport.ps1](Get-JobMarkerReport.ps1) takes one explicit local scene and [inventory](Get-PackInventory.ps1) project paths. Pass `-Project @()` to check a scene without optional projects. The inspector stops the report on hierarchy or marker issues. Disabled rows remain visible when other markers are enabled. Check `Enabled` separately from the ID match.

| Mapping | Meaning |
| --- | --- |
| BuiltIn | [Citizen or Courier](../../Code/Roleplay/Api/Jobs.cs), identified by `drn.citizen` or `drn.courier`. Neither requires a project definition. |
| Matched | Exactly one Job row defines the ID. |
| Missing | No supplied Job row defines the custom ID. |
| Ambiguous | Multiple Job rows define the ID. Supply each project once and resolve duplicates. |

Run the [Elmbridge companion block](JobAgendas.md#generate-an-elmbridge-companion-offline) in this session. Keep the original scene and label while changing the job ID in a separate project.

```powershell
$briefProject = Join-Path $companion 'elmbridgeagenda_briefs.sbproj'
$alternate = Join-Path $workspace 'alternate-job'
New-Item -ItemType Directory -Path $alternate -ErrorAction Stop | Out-Null
$renamed = & ./Docs/Addons/New-JobPack.ps1 -Workspace $alternate -JobId 'elmbridge.curator' -DisplayName 'Town Archivist'
$otherProject = Join-Path $renamed 'elmbridge_jobs.sbproj'
& $report -Scene $sceneFile -Project $briefProject
& $report -Scene $sceneFile -Project @($otherProject, $briefProject)
& $report -Scene $sceneFile -Project @($project, $briefProject)
```

Expect `Missing`, `Missing`, then `Matched`. An agenda only references a job. A changed ID creates a different job. For a label edit, [preserve the original ID](Versioning.md). Serialized checks cannot see external map contents, prove approval or eligibility, or predict safe placement.

## Supply approvals on the dedicated host

At scene startup the host discovers mounted job definitions and loads operator approvals. It looks for points when preparing a spawn for a ready player. The built-in placement path uses only that player’s current job ID. You can use the broader query below to inspect all approved points without moving anyone.

The host needs exactly one active, loaded launch map in the current scene. An unloaded map, two eligible maps or a change of map during discovery leaves the host without a preferred point. The catalog helper accepts a caller-supplied subtree and does not establish that it belongs to the launch map. A successful scan alone cannot predict placement. The host also checks ground, clearance and occupancy and prefers a point away from the previous spawn.

For Harbor, mount the job pack and [approve the clerk](JobAdmission.md#host-refresh). Confirm the refresh succeeded. Supply current optional IDs from `Rp.Server.GetApprovedJobs(scene).Select(job => job.Id)` using `DarkRPNext.Api` and `System.Linq`. Filter built-ins with [Rp.Jobs.IsBuiltInAvailable(scene, info.Id)](JobAdmission.md#built-in-host-availability), then add each enabled ID once using `Rp.Jobs.GetCanonicalId(info.Id)`. The built-in menu alone conveys no approval.

In compiled server code, pass the current gameplay scene, trusted map root and that fresh sequence of IDs.

```csharp
if ( !DarkRPNext.JobSpawnCatalog.TryDiscover( scene, mapRoot, approvedJobIds, out var points ) ) return;
foreach ( var point in points )
{
    // Read point.JobId, point.PointId, point.Position and point.Rotation.
}
```

The read-only snapshot contains detached world poses in ordinal `PointId` order. Unapproved jobs contribute no rows. A valid scan with no matches succeeds with an empty list. Duplicate or malformed approvals, ambiguous active markers, invalid active IDs or poses, and stale scenes or roots fail the scan with an empty list. Validation precedes approval filtering, so a duplicate for an unapproved job still fails the scan.

## Refresh and unload

Discard old results before changing approvals, markers, mounts or scenes. To remove Harbor, follow [job and agenda teardown](JobAdmission.md#unload-and-recovery) and confirm a successful `rp_jobs_refresh` before unmounting. A rejected refresh can retain earlier approvals. Leave results cleared until a successful refresh and rebuild. The helper cannot detect outdated IDs supplied by the caller.

Reacquire the trusted root on every map load. Rediscover after moving or disabling points and after restoring a pack and its approvals. The catalog holds no subscriptions or scene references. The host remains responsible for admission and any later safety or placement decisions.

**Removing a pack during selection.** A successful withdrawal during an admission callback stops the pending selection, even if the same ID is approved again before the callback returns. Retry with a fresh request after restoration. Unmounting Harbor first can leave the pending selection eligible. If the operator file still names the missing job, refresh can fail and the last approved clerk can still use map points. Remove the stale approval, refresh successfully and verify the clerk is absent from the approved list. A compiled provider has a separate [registration lifetime](JobAdmission.md).
