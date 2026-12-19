# Optional custody points

A map can label positions and facing directions for detention or release. The marker and catalog supply location data only. They grant no authority, start no timers and never move players.

Trusted compiled modules can separately register a [proposed custody veto](Rules.md#proposed-custody-veto) or [observe committed changes](Events.md#custody-changes). Point discovery never runs these callbacks.

## Map setup

1. Create a separate child object for each point beneath the launch map's `MapInstance` object. Nested children work. Keep the launch root itself free of custody markers.
2. Set the object's world position and facing. Add **DarkRP Next → Custody Point Marker**. Enable the object, its ancestors and the marker.
3. Enter a stable `PointId` using the [canonical ID rules](README.md#canonical-addon-ids). Choose a `Purpose` explicitly. The default `Unspecified` fails validation.

| Example PointId | Purpose |
| --- | --- |
| `harbor.hall` | Detention |
| `harbor.reception` | Release |

Use one active marker per object. Active IDs must be unique across both purposes. Keep the same ID when renaming or repositioning the object.

## Local Harbor fixture

The [HarborCustody source](../../Examples/Addons/Compiled/HarborCustody.Server.cs) is an optional compiled layout for an isolated test map. It needs no Workshop pack. The Harbor job addon supplies no map geometry. The fixture has no startup hook or player actions. Leave custody gameplay disconnected during author checks.

1. Compile the file once with the private server build and `SERVER` defined. Use an empty, trusted launch map with one active loaded `MapInstance` and no existing custody points or enabled spawn points beneath it. Keep players out during setup because the public fallback is an ordinary spawn.
2. On the dedicated host game thread, choose a finite world position `hall` eight units above a flat, unobstructed floor. Allow 512 units along world `Vector3.Forward` with clear floor and headroom around all three locations. Pass the launch object's exact root to `CityExamples.HarborCustody.TryCreate(scene, mapRoot, hall, out var group)` from a trusted same-assembly caller. Check the boolean and retain the successful group. A second installation should fail.
3. Inspect this hierarchy or author it manually. All three children face yaw zero. The offsets are world units from the hall.

```text
Launch root (MapInstance, UseMapFromLaunch)
  Harbor custody example
    Hall           +0     CustodyPointMarker  harbor.hall       Detention
    Reception      +256   CustodyPointMarker  harbor.reception  Release
    Public square  +512   SpawnPoint
```

4. Run the lookup below. Expect exactly two rows in the displayed order with matching purposes. The [public fallback](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyFallback.Server.cs) searches active spawn points by priority separately. It requires a strict descendant of the same root. Other public spawns can change which candidate wins.
5. Destroy only the returned group with `group.Destroy()` before unloading or replacing the map. After destruction completes, expect an empty catalog and no fixture spawn. Reacquire the root on a new scene.

### Placement checks

The [standing check](../../Code/Roleplay/Core/Server/GameManager.SpawnPlacement.Server.cs) traces from 4 units above to 32 below the point, excluding triggers. Require a floor hit outside solid geometry with normal Z at least 0.7. Feet are one unit above impact. Allow a 32 by 32 by 72 player hull, another unit of upward sweep and a clear occupancy check. The host retains yaw only.

[Admission preflight](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyPreflight.Server.cs) requires three distinct grounded positions. During [recovery](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyExit.Server.cs), release and public fallback must each clear **every** detention marker by more than 128 units both before and after grounding. Exactly 128 fails. Block reception and expect recovery to consider the public square. Block both and expect recovery to remain pending. A fallback cannot replace a missing release marker during admission.

For QA, swap the two purposes. The catalog accepts both values, so compare each ID and purpose explicitly. Move the group outside the map and expect zero rows. Moving only the public spawn outside leaves both rows but removes the fallback. Passing the group as root or replacing the launch root during discovery must reject the scan.

**Evidence still needed for INT-51.** The checked-in startup scene requests a launch map. No verified map build with this layout, native floor and hull traces, occupied-exit observations or independent host confirmation of remote player movement is supplied. Record the map ID and revision, raw and grounded poses, spawn priority, blocked cases, reconnect and scene replacement on a dedicated host. A catalog result alone cannot confirm safe egress.

## Dedicated host lookup

Supply the current gameplay scene and the exact `GameObject` of the trusted launch map as `mapRoot`. Review the map source and keep untrusted objects out of its hierarchy. The catalog verifies the current root against the single active, loaded `MapInstance` with `UseMapFromLaunch` enabled.

```csharp
if ( !DarkRPNext.CustodyPointCatalog.TryDiscover( scene, mapRoot, out var points ) ) return;
foreach ( var point in points )
{
    // Read point.PointId, point.Purpose, point.Position and point.Rotation.
}
```

The read-only result contains detached world poses sorted by ordinal point ID. Disabled markers and inactive objects are omitted. Either purpose can be absent. A valid map with no active points returns `true` and an empty list.

## Failure and unload

A missing or ambiguous launch map, an incorrect root, an editor or stale scene, or a map change during discovery returns `false` and an empty list. A marker on the launch root, duplicate active ID or owner, invalid ID, unknown purpose or invalid world pose also rejects the entire result. Check that position and rotation are finite and the rotation is nonzero.

Discard previous rows on failure, unload or scene change. Reacquire the trusted root and scan again after loading, moving, enabling or correcting markers. For a quick check, give both sample markers the same ID. Expect failure with no rows. Restore the distinct IDs and verify that `harbor.hall` appears first.
