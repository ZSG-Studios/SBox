# Custody placement checks

[TryCustodyLocation](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyLocation.Server.cs) is a private, server-only query on the current GameManager. It returns a candidate transform for one explicit purpose. It has no authority to detain, release, move a player or change a timer.

## Map requirements

Follow the [custody marker guide](../Addons/CustodyPoints.md). Place separate Detention and Release markers beneath the active launch map. Keep the root free of markers, use a distinct object and stable point ID for each, and provide several clear exits. A release point should lead to an accessible public area outside the holding space. Ground and hull checks alone cannot establish that a player can leave the area.

The dedicated host requires one active loaded launch map in the current gameplay scene. A second loaded launch map makes the choice ambiguous. Scenery maps do not supply points. Invalid or duplicate active markers can reject the entire catalog, including otherwise valid points for the other purpose.

## Selection

1. Request either `CustodyPointPurpose.Detention` or `CustodyPointPurpose.Release`. The catalog supplies candidates in ordinal point ID order. The two purposes never substitute for each other.
2. The [standing-location helper](../../Code/Roleplay/Core/Server/GameManager.SpawnPlacement.Server.cs) checks ground, slope, player hull and occupancy. It skips obstructed candidates. The accepted transform uses grounded feet, yaw and unit scale.
3. Before returning success, the service checks the current manager, scene, map instance, root and map name again. Fresh discovery must still contain the selected ID, purpose and original world position and rotation. An invalidated choice fails the request. On false the output is default and must be ignored.

A result is a momentary observation. No space is reserved. The lifecycle owner must revalidate the player, scene, applicable authority and placement immediately before acting, especially after callbacks or another player's move. This query does not depend on the JobSpawns switch.

## Set up independent public exits

Add native **Spawn Point** components to separate active child objects beneath the reviewed launch map. Place them on clear, walkable ground in public areas with an unlocked route out. Keep temporary builds and player-authored objects outside the trusted map hierarchy. Review **every** eligible native spawn, including low-priority ones. Native spawn points have no public-access flag. Clearance alone cannot verify that doors open or that a route reaches the street.

Keep the primary Release markers and these backup locations physically separate. Allow more than 128 world units from every active Detention marker to both the authored spawn and the grounded feet. The lookup measures straight-line 3D distance and excludes exactly 128. Leave extra space for floor adjustment and player traffic. Prefer several independent exits so a single obstruction cannot block them all.

[TryCustodyFallback](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyFallback.Server.cs) is a private release-only query. It needs a valid, nonempty custody point catalog even when no Release marker is usable. It uses native `SpawnPoint.GetAllByPriority` ordering, highest priority first with ties shuffled. It skips the launch root, outside objects, disabled or invalid spawns, points within the detention exclusion distance, and any location that fails the same ground, hull or occupancy checks as a primary exit.

Before returning a location it verifies the map, custody catalog, spawn membership and authored pose again. A changed selection fails the lookup. With no eligible spawn it returns false and leaves the output at default. It never synthesizes a destination at world origin or uses the ordinary respawn routine's best-effort occupied fallback. A real authored spawn at the origin still has to pass every check.

## Release and fallback obligations

- Before enabling detention, verify the complete exit path, including a separate safe fallback. Decline a new detention when a suitable holding location or reliable release path is unavailable.
- An expired or validly released entry must end restrictions on time even if no exit point is available. Never extend or recreate the [timer](Timers.md) to wait for geometry, staff or a reconnect. Automatic expiry must work independently of manual permissions.
- When the primary release query fails, the future lifecycle owner should call `TryCustodyFallback(out var location)` for a fresh candidate. Recheck the same player and scene before use. Discard prior locations on a disconnect, intervening callback or map transition. Resolve a returning player's safe exit independently of expired detention state.
- If no safe destination can be verified, keep restrictions lifted, flag the map for operator recovery and block further detention until the exit path works. Clear the obstruction or repair the map, verify the public route and repeat both lookups from the current scene. Never reuse a stale pose or place someone back in detention. The fallback query performs no movement and has no automatic caller.

## Verification

Use two detention points with IDs `qa.a` and `qa.b` and one release point `qa.exit`. Occupy the first detention point and expect the second. Occupy both and expect detention failure while the independent release remains available. Disable the exit and verify release fails even with clear detention points. Repeat with a blocked hull, missing ground, map unload, ambiguous launch maps and a marker moved during the final scan.

For a dedicated fallback check, block the primary exit and occupy the highest-priority public spawn. Verify that a clear lower-priority spawn is eligible. Then block all public exits and verify failure with default output. Repeat with a spawn exactly 128 units from detention, an empty catalog, a replacement map and no native spawns. Walk each approved route all the way to the street before enabling custody.

Isolated primary placement simulations used the production catalog and standing helper with simulated scene and physics data. Actual geometry, accessibility, simultaneous placements and recovery on a dedicated host remain integration checks.
