# Buildkit | Safeguard

[Steam Workshop release](https://steamcommunity.com/sharedfiles/filedetails/?id=3860503892) · [DEV build](https://steamcommunity.com/sharedfiles/filedetails/?id=3860503645)

Enable one edition per session. Install the same edition on all peers.

Open **Utilities → Safeguard → Sharing** to choose another player. Aim at an owned, unpaid prop and refresh the selection. Share **Keypad** for that prop, or trust the player across eligible builds. It starts off and lets a guest use automatic code entry on compatible devices. To end access, revoke Keypad in every scope where you granted it. Revoke each permission separately or clear both scopes with **Revoke all**. Admins can edit grant limits, lock picking, ghosting, damage, movement and pickup rules in **Utilities → Safeguard → Server**. Review the slow-frame action before selecting Remove, which can destroy builds.

**Build and wire** lets that player use the physgun, carry, tools and wiring on the prop and what you yourself joined to it with welds, ropes, wheels and the like, or on all your builds. Parts that are only wired to it are not included: share those too. Nothing they or anyone else joins or wires to it stretches the share to your other builds: a Duplicator copy leaves those out and says so. Adding to a copy with Run also drops what is no longer shared. That includes removing and copying. It has no timer: it lasts until you revoke it. Players you share **all your builds** with are remembered by Steam account in this game's data on your own computer and offered again to each server you join, which takes them for your builds only and within its limit. A share of one build ends with the map or the server. Revoking it for all your builds takes back that player's single builds too. Remembered players who are not there are listed with their own **Revoke**, and **Revoke all** forgets everyone. Keypad entry stays its own switch, paid builds are never shared and server rules still apply. With Sandbox's Prop Protection on, Sandbox refuses other players first and this has no effect.

Your game may provide its own controls and hide either section. If neither section is available to you, Safeguard disappears from Utilities. Existing grants still expire normally, and physics protections continue to run. Game authors can [configure the available sections](Api.md#game-specific-utilities).

See the [Safeguard API](Api.md) and [architecture guide](Docs/Architecture.md) for integration.

## Ghosted props

The local ghost view starts automatically on every peer. The host sets `safeguard_ghost` on a prop and its colliders. Each peer draws the model at 45% of its current alpha and restores the latest tint when the tag clears. The renderer’s saved tint stays unchanged.

The tag names are compatibility defaults. To replace them, call this once on every peer before the first `Current()` call or scene startup. Check its return value. Invalid settings leave defaults intact. The first read or successful configuration locks the settings for the script lifetime.

```cs
bool configured = SafeguardGhostSettings.Configure(
    "ghost_prop", "pickup", "fixture", "fixture_pass", "player", "playercontroller", true, 0.45f );
```

The last two arguments control collision rule installation and the alpha multiplier. Use distinct lowercase tags with letters, digits or underscores. The tags `solid` and `world` are reserved. If the game supplies its own collision rules, pass false.

The scene collision rules let `player` and `playercontroller` pass through ghosts and trigger `safeguard_pickup` objects. Pickups ignore each other. Fixtures tagged `safeguard_fixture` ignore ghosts and vehicles tagged `safeguard_fixture_pass`. These rules run independently of the optional tool bridge.

Compiled hosts can use the [physics API](Physics.md) and configuration examples instead of the Sandbox physics scripts. Use one physics implementation per game.

## Compiled host integration

Link every `Assets/Code/Core/*.Server.cs` file into a compiled game and import `Buildkit.Safeguard`. Use the supplied PropAction enum throughout the consuming game. These files are source for compiled hosts only. The Sandbox addon runs the scripts under `Assets/safeguard`.

* `PropPolicy` checks a `PropAction` for one root. `PropDepartures` tracks offline grace periods.
* `PropShares` applies each `ShareWindow` and returns a `ShareResult` for grant changes.
* `TrustedBuilders` binds trust to live sessions and checks the host’s connected-build policy.

Construct once per host scene. The last callback must validate **all** targets against one snapshot of the connected build, including incoming links. For a ledger with the original scene methods use this adapter inside its constructor.

```cs
Builders = new TrustedBuilders( scene, () => Get( scene ) == this, () => Enabled,
    departed.Offline, ShareSettings, Policy, (owner, target, related) =>
    {
        var eligible = EligibleBuilds( id => id == owner );
        bool Covered( GameObject go ) => go.IsValid() && !go.IsDestroyed && go.Scene == scene
            && go.Root.IsValid() && eligible.ContainsKey( go.Root ) && AttributedTo( go, owner );
        return Covered( target ) && related.All( Covered );
    } );
```

Call Disconnect on leave, InvalidateCheck on authorization changes during traversal, and Dispose on scene release. Supply monotonic host time to ShareWindow. Use one new PropPolicy per spawn. MarkPaid clears shares and prevents delete and duplication.

## Sandbox addon

Mount `safeguard.sbproj` on `facepunch.sandbox`. It has no companion addon dependencies. The Safeguard scene systems start the host listener and local view on the first active game update. Integrations can retrieve them with `SafeguardHost.For( Scene )` on the host and `SafeguardGhostView.For( Scene )` on each peer. Repeated calls reuse the scene instances.

The listener observes post-spawn and post-tool created roots. A custom spawner outside these events should call TrackSpawn once after building the hierarchy. Only supply newly created roots from a trusted host creation path. Never expose registration, MarkPaid or Install to a client. The ledger refuses unknown roots, foreign ownership, protected objects and stale sessions. A build changed by welds, wires, copies or undo is recorded again from what is there. It is refused when something in it belongs to someone else, a separate physics body with no owner was added to it, its owner has changed or left, or the part asked about left it for an object that is not the owner's. Players sitting on a build are ignored. Host-only link metadata is never part of the record. Link metadata is a child with no children of its own, `NetworkMode.Never`, the `NotNetworked` flag, exactly one `ManualLink` and at most one `Ownable` matching the root owner. It never becomes an editable member. The ledger itself survives neither a new session nor a new scene; a restored build is registered again from its `Ownable`. Grants and paid marks are not restored. The addon leaves disconnected objects in place.

The collision guard works only for a host game that hears collisions itself and calls `SafeguardPropSafety.RecordCollision()` once per start; Sandbox addons cannot hear them. It freezes a player-made prop over the limit, 80 a second by default, and tells its owner. The world, players, and anything joined to a seat or vehicle someone is using are never frozen.

### Builds that move

For freezing, throwing and ghosting, a build is what welds, wheels, hinges and sliders join; ropes and wires join nothing here. **Unfrozen per player** counts each build once and **Unfrozen parts per player** (150) counts its parts. **Unfrozen total** counts parts and takes from whoever has the most. Builds freeze whole, and parts rigidly welded to something frozen are not counted. On springy welds, the Weld tool's default, they are not counted while they hardly move.

A build someone sits in, holds or drives is in use. The per-player limits never freeze what a player holds, sits in or drives, though it counts; an NPC or a mounted physgun is no player. They also leave one build of each player loose, whatever its size: the one in use, else the one with most loose parts that count, and a single prop never takes that place from a joined build, so a craft flies as its base is let go. The player's other props and builds still count and freeze first. **Unfrozen total** still applies to that build, last, unless it is in use and fits the part limit. Being in use never lets it pass through a stranger less. Who moves a prop decides who is safe from it: whoever holds it, else drives it, else sits in it, else its owner together with whoever let go of it in the last 5 seconds. That player is safe, and so is a player who shared all their builds with them. To everyone else a prop coming at them turns passable where it meets them: above **Push speed**, or above 5 units a second while held or driven. A part someone else stands on stays solid and the build is slowed instead; a held or driven part cannot be slowed, so it turns passable once it is about to touch. A prop someone holds or drives passes through a player standing on it. Someone standing on one part of a build is still protected from its other parts, measured against the floor under them. On a build nobody holds or drives, someone who jumps aboard or stands on loose cargo in it keeps riding it (after a jump for up to a second and a half while above or inside it), so the walls of a moving craft stay solid and it is not slowed. Only the part that would hit counts: one nobody else is on turns passable and leaves the build's speed alone. For a quarter of a second after a release, the whole build is held to **Maximum throw speed**; falling and thrusters afterwards are not. Sitting, walking on, riding, leaning or walking into a prop does nothing. A ghost turns solid once nobody it caught is inside; someone who walks in later keeps it open for about 3 seconds at most.

The floor under a rider gives way when that part itself is held or driven, when a held or driven build carries it faster than 20 units a second under their feet, or when it is thrown under them. Standing up from a seat gives the player no speed. For a second and a half, a part of the craft they sat in that comes at them faster than the push speed turns passable, for everyone, and nothing of the craft is braked for them, so the craft flies on. A floor sliding under their feet stays solid, and so does a parked or slow craft. Picking the craft up ends this. Thrown means let go of faster than the surf speed, measured against the floor the holder stood on: a lift or crate set down gently, or on a moving deck, keeps its rider, and a throw is over once the prop has slowed. A prop set going some other way, such as by a rope or an explosion, is left solid; prop damage is still blocked.

On lag the guard takes loose props first. If the lag returns within a minute it takes parked builds, then self-driven ones, and the largest build in use. A build in use is frozen, never removed. Whenever something of yours is frozen or removed, a notice says why and names the rule. (none of this has been checked in game)

### Server rules

Rules the server owner changes in Utilities are saved on the host, in `safeguard/rules.txt` in the game's data folder, and applied again after every restart, map change and load. Change the rule back to undo it, or delete the file. Changes by other admins last until the next of those.

### What Safeguard protects

**Protect builds** is on by default, under **Utilities → Safeguard → Server → Access**. The host and admins are exempt, and a refused player gets one notice at most every two seconds.

| Another player tries to | Result |
|---|---|
| Grab, freeze, unfreeze, pull or launch your build with the physgun | Blocked by Safeguard on the host, including builds welded or roped to yours. A physgun mounted in the world counts as its owner, and one that belongs to nobody gets hold of no protected build |
| Pick your prop up with Use | Blocked by Safeguard |
| Point the tool gun at your build (remover, colour, material, attachments and so on) | Blocked by Safeguard. A modified game could pass a different target to the host; only Sandbox's Prop Protection stops that |
| Weld, rope or attach something to your build | Blocked by Safeguard: the host also removes a joint that reaches into it |
| Lock you out by joining something to your build, after you shared it or as host or admin | Not possible: what others joined never counts against you. You can grab, freeze and unfreeze parts their owner joined, and use tools on those joined directly to yours. Nobody gets rights to a build by joining something to it, or through what a latch or data socket caught by itself |
| Copy your build with the duplicator | Refused by their own game only; a modified game can copy it |
| Use the context menu, the Inspector (delete, break, ignite) or Sandbox's own wires on your build | Only Sandbox's Prop Protection |
| Shoot, burn or break your prop | Not blocked. Sandbox gives addons no way to stop damage to props |
| Sit in your seat | Not blocked |

Sandbox's Prop Protection (`sandbox.ownership.checks`, off by default) covers the context menu and anything else Safeguard cannot hear; the Access page shows whether it is on. Tools that change, weld or remove something are judged by the first thing under the crosshair, or under the mouse while the context menu is open, up to 4096 units away. Sandbox's tools that only place something of your own work anywhere; what they attach to another player's build is removed again, together with the new part. If something you welded reaches a build that is no longer shared with you, you cannot grab yours until you remove that weld. **Build and wire** opens all of this, **Keypad** none of it. Props of a player who left are free for everyone, like unowned map and server props.
Lockpicks and hacking pads from Access open another player's door lock. Turn off **Others can pick locks** under **Utilities → Safeguard → Server → Access** to leave that to the host, admins and players with edit rights.
### Buildkit Play

Play binds `BuildkitSafeguardBridge.Install()` to each scene's current host, including maps without a test meter. This bridge belongs to Play. The four building addons can load independently. A host using the bridge still checks stock ownership and tool permissions. The bridge can veto an edit or duplication of a tracked root. A loaded object has no spawn event, so the ledger takes its owner from the server's `Ownable` the first time it is checked: that owner can edit it, others cannot. Objects with no owner, or whose owner has left, stay open under the tool's own rules. It refuses stale registrations.

Run the following checks from the main checkout with the saved Play editor idle. The first command checks the compiled policy outside Play. The two Play suites cover Safeguard itself and its interaction with the installed tools.

```powershell
pwsh -NoProfile -File safeguard/Tests/Test-Core.ps1
./tools/Safeguard/Generate.ps1 -Check
./tools/Check.ps1 -Only safeguard -Compile
./tools/Test.ps1 -Only safeguard
./tools/Test.ps1 -Only integration -Filter Safeguard
```

The integration fixture sends synthetic tool events. Verify physical input, two-player sharing and session replacement separately.

### Host examples

Use the authenticated caller and a host-resolved target. A tool must still perform normal range, target, setting and quota checks. Repeat authorization at commit time after any asynchronous work.

```cs
var guard = SafeguardHost.For( Game.ActiveScene );
if ( !guard.IsValid() || !guard.Can( caller, target, SafeguardAction.Edit ) ) return;
// Apply the validated edit synchronously.
```

```cs
// Owner request, one root. Pass false to revoke.
guard.SetGrant( caller, target, recipient, SafeguardAction.Collisions, true );
// Owner request, all eligible roots for this session.
guard.Trust( caller, recipient, SafeguardAction.AxisLocks, true );
guard.RevokeAll( caller );
```

Set Seconds (1–86400, default 300) and Limit (0–64 recipients per table, default 8) on the host. Renewals replace the deadline. All three permissions share a recipient slot and expire independently. A zero limit clears entries on refresh. MarkPaid removes root grants, prevents delegation, and denies delete and duplicate even to the owner. Owner returns the current connection or null.

### Extensions and boundaries

Install replaces the scene's three callbacks together. A true first result vetoes the requested action. The second may grant only axis locks or collisions on unpaid builds. The third admits a held tool before it acts. Use null for an unused callback. Exceptions, recursive Can calls and callback replacement during a decision fail closed. Action numbers in order are Edit (0), AxisLocks (1), Collisions (2), Delete (3), Duplicate (4) and Keypad (5). The optional Keypad service requires an explicit player grant. See the [host API](Api.md#keypad-entry).

```cs
guard.Install(
    (actor, go, action) => go.Tags.Has( "city" ),
    null,
    (actor, mode) => !mode.GameObject.Tags.Has( "building_disabled" ) );
```

Keep optional adapters in the consuming host project. For independently shipped tools, bind an engine-type delegate there, for example `(Connection who, GameObject go) => guard.IsValid() && guard.Can( who, go, SafeguardAction.Edit )`. No addon needs to reference this package unless it uses the API.

Sandbox's pre-tool event lacks the complete affected target set. It can cancel a tool, but cannot authorize an individual mutation. Stock HasAccess, context and undo paths retain their own rules; the physgun, tool gun and carry also ask Safeguard, Circuit's Wire tool included; Sandbox's own wires ask only HasAccess (see What Safeguard protects). This addon cannot enforce Can on code that never calls it or widen a stock refusal. Check every affected root before a multi-root edit. Delegated checks conservatively refuse cross-root joints, manual links, ropes and cleanup attachments, including incoming links. They scan the scene, so call them at action time, outside per-frame previews. Custom link types require an additional host veto. Game-specific role, economy, cleanup and UI policies remain with the consuming host.
