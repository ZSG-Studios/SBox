# Prop safety: anti prop-kill, ghosting, push and lag guards

**On by default.** Props never hurt players, a prop spawned or held around a player turns into a ghost they walk through, props can't push, carry or lift players, and the host stops physics spam and lag ([design](../Architecture.md#prop-safety-anti-prop-kill-ghosting-push-and-lag-guards)). Ownership, sharing and build permission are separate ([building](BuildingLimits.md)).

The dedicated host reads `darkrp/physics-safety.json` under `FileSystem.Data` when the scene starts. Apply edits with `rp_physics_reload` on the host console. A missing file or `{}` means the defaults below. An invalid or unreadable file never turns protection off: the host logs the reason with `[drn.physics]` and keeps the rules it already has (the defaults on first load). Check the active rules with `rp_physics_status` (add `props` to list the newest player-made props and why each is ghosted).

## What players see
- A prop that is ghosted is drawn see-through for everyone, its owner included. Players walk through it; it still rests on the world and other props and still stops bullets.
- It stays a ghost while any player is inside it or standing on it, so it can't be frozen around someone to trap them. It turns solid again by itself once everyone is clear.
- A prop thrown, flung or punted slows to `MaxThrowSpeed`; a launch faster than `FreezeThrowAbove` freezes it in place.
- City NPCs (store clerks, doctors, tellers), store counters and shelves can't be hurt, killed or grabbed with the physgun, and props pushed into them pass through instead of shoving them.
- Dropped cash and other world pickups: players walk through them (they can still pick them up by touch or Use), they never hurt anyone and can't be stood on, thrown hard or piled up. Pickups that land close together merge into one, an area holds at most `PickupsPerArea`, and a pickup nobody collects is removed after `PickupLifetime` seconds.

## Turning parts off

| To turn off | Write |
| --- | --- |
| Everything | `{ "Enabled": false }` |
| Prop damage protection (props hurt players again) | `{ "BlockPropDamage": false }` |
| Protection from player-made explosives and entities | `{ "BlockSpawnedDamage": false }` |
| Vehicles hurting players | `{ "AllowVehicleDamage": false }` |
| Throw speed limit | `{ "ThrowLimit": false }` |
| Spawn and hold ghosting | `{ "Ghosting": false }` (or `GhostOnSpawn`, `GhostHeld` alone) |
| Push, surf or climb protection | `{ "AntiPush": false }`, `{ "AntiSurf": false }`, `{ "AntiClimb": false }` |
| City fixture protection (NPCs, counters, shelves) | `{ "ProtectFixtures": false }` |
| All physics guards | `{ "Guards": false }` |
| One guard | `{ "MaxUnfrozenPerPlayer": 0 }`, `{ "MaxUnfrozenTotal": 0 }`, `{ "LagFrameMs": 0 }`, `{ "CollisionSpamPerSecond": 0 }` |
| Pickup protection (dropped cash becomes an ordinary solid object, never merged or removed) | `{ "Pickups": false }` |
| One pickup limit | `{ "PickupLifetime": 0 }`, `{ "PickupMergeRadius": 0 }`, `{ "PickupsPerArea": 0 }`, `{ "MaxPickupsTotal": 0 }`, `{ "PickupMaxSpeed": 0 }` |

## Fields

| Optional field | Default | Accepted value and effect |
| --- | --- | --- |
| `Enabled` | `true` | Master switch |
| `BlockPropDamage` | `true` | Cancels impact and crush damage to players from any physics object (thrown, pushed, falling, map props included), and fall damage after a prop launched them |
| `BlockSpawnedDamage` | `true` | Cancels any other damage to players whose source is a player-made object: explosive props, spawned entities and NPCs. Weapons are never counted as player-made objects |
| `AllowVehicleDamage` | `true` | A vehicle with someone in the driver seat still hurts players it hits, and its driver still takes crash damage. A driverless vehicle counts as a prop |
| `ThrowLimit` | `true` | Limits props for the 5 seconds after a player handled them (physgun release, punt, hand throw) |
| `MaxThrowSpeed` | `500` | Units per second, 50–10,000. Above 2,500 also set `FreezeThrowAbove` (to 0 or at least this value), or the file is refused |
| `FreezeThrowAbove` | `2500` | Freeze instead of slow, 0 (never) or `MaxThrowSpeed`–50,000 |
| `Ghosting` | `true` | Spawn and hold ghosting |
| `GhostOnSpawn` | `true` | A new or pasted prop that overlaps a player is a ghost until nobody is inside it |
| `GhostHeld` | `true` | A prop held with the physgun or by hand is a ghost while a player is near it |
| `GhostHeldRadius` | `250` | Units, 0–5,000. 0 makes every held prop a ghost |
| `AntiPush` | `true` | A prop moving faster than `PushSpeed` that touches a player becomes a ghost |
| `PushSpeed` | `40` | Units per second, 0–5,000 |
| `AntiSurf` | `true` | A prop moving faster than `SurfSpeed` with a player standing on it becomes a ghost |
| `SurfSpeed` | `60` | Units per second, 0–5,000 |
| `AntiClimb` | `true` | A held prop with a player standing on it becomes a ghost (no prop climbing or lifting) |
| `ProtectFixtures` | `true` | City fixtures (business NPCs, store counters and shelves that their module tags `drn_fixture`) take no damage of any kind, cannot be grabbed with the physgun,, a prop pushed sideways into one faster than `PushSpeed` becomes a ghost against it, and a vehicle (driven or rolling) moving near one faster than `PushSpeed` passes through fixtures only (it still hits players and props). Off under `Enabled: false` too |
| `Guards` | `true` | The four guards below |
| `MaxUnfrozenPerPlayer` | `40` | Unfrozen player-made props one player may have; the newest beyond it are frozen. 0–10,000, 0 = no limit |
| `MaxUnfrozenTotal` | `300` | The same for the whole server. 0–100,000, 0 = no limit |
| `LagFrameMs` | `150` | A host frame longer than this counts as lag. 0–10,000, 0 turns the lag guard off |
| `LagFrames` | `5` | Lag frames in a row before the guard acts, 1–600. It then waits at least 10 s before acting again |
| `LagAction` | `"Freeze"` | `"Freeze"` or `"Remove"` every moving player-made prop nobody holds |
| `CollisionSpamPerSecond` | `80` | A prop colliding more often than this is frozen. 0–100,000, 0 turns the check off |
| `Pickups` | `true` | World pickups (dropped cash, registered by their owner through `IDrnSafePickup`) are non-solid to players (touch still collects), never cause damage, and follow the limits below |
| `PickupLifetime` | `300` | Seconds a pickup lies in the world before it is removed (its owner journals what it held). 0–86,400, 0 never removes it for age |
| `PickupMergeRadius` | `64` | Pickups of the same kind that come to rest this close merge into the older one. 0–2,000 units, 0 never merges |
| `PickupAreaRadius` | `512` | The radius the area cap counts in. 0–10,000 units, 0 turns the area cap off |
| `PickupsPerArea` | `10` | Most pickups in one area: the newest merge into older ones of the same kind, else the oldest are removed. 0–1,000, 0 = no limit |
| `MaxPickupsTotal` | `200` | Most pickups on the server; the oldest beyond it are removed. 0–10,000, 0 = no limit |
| `PickupMaxSpeed` | `400` | Units per second, 0–10,000, 0 = no limit |

Held props and occupied vehicles are never frozen by the guards. A player-made prop whose position or motion stops being a finite number is removed (crash guard, under `Guards`). Each read starts from the defaults, so a file only needs the fields you change. Field names are case-sensitive. Unknown or repeated keys, quoted numbers, nulls and fractions fail validation. Validate against the [schema](physics-safety.schema.json). Examples: [every field at its default](physics-safety.example.json), [a building server](physics-safety.build-server.json) (more unfrozen props, no hold ghosting).

## Staff logs
Every action is logged on the host console with the tag `[drn.physics]`, at most once every few seconds per player and kind: blocked prop damage (victim, prop, owner and who last handled it), frozen throws, collision spam, unfrozen limits and lag guard actions (with the top owners), and pickups removed for age or caps.

## Editor
In editor play mode the host runs the defaults (there is no server file in the editor). `rp_physics_status props` in the editor console shows what each prop is doing. With `rp_dev_session 1`, `rp_dev_physics inside|step|push|throw|hurt|fixture|clerk|car|spam|pile|cap|clear` stages each case next to you and logs what happened against what is expected.
