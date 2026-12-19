# Server evidence

## Starting loadout and item drops (#2b), snapshot 04e54c2 (includes b2dff90, 98663d1), 2026-12-18

Editor dev session (`rp_dev_session 1`, `sandbox.reequiplast 1`, scene `minimal`), driven only with sbox-cli `run_csharp` (no input, no focus). Weapons listed from the local player's `PlayerInventory.Weapons` (prefab source).

| Case | Seen |
|---|---|
| First spawn | physgun, toolgun only. Remembered hotbar: physgun, toolgun |
| Pick up usp, crowbar, camera (as from the world), then forced `Respawn` with Re-equip Last on | Before: physgun, crowbar, toolgun, usp, camera. After: physgun, toolgun (+ Downtown's Keys tool). No camera, crowbar or pistol |
| Own `dev.pistol` (dev profile set directly, as after a dev-shop purchase), forced respawn | colt1911 kept after respawn; no camera |
| Drop 2 apples (`RequestItemDrop`), pick up (`RequestItemPickup`) | apples 5 → 3, one drop object `goods.apple x2`; after pickup 5, no drop left |
| Drop key with the physics gun held (`RequestHeldWeaponDrop`) | refused, nothing dropped |
| Drop key with the owned pistol held | drop `dev.pistol x1`; pistol left the hands |
| loadout-drop-pistol-1280x720.png | Dropped pistol box with its "Pick up" prompt; hotbar shows only physgun and toolgun |

Found: Downtown's Keys tool (attached to the player object, source `player.prefab`) was lost on the second respawn; the guard now ignores weapons that are not their own prefab instance (fixed after this run, not re-seen).
Not seen: a dedicated server (the dedicated path uses the same guard with the server owner's StartingLoadout); a natural death (forced respawn only); a second player picking up a drop; the real G key (needs focus); the dev label shows the product id (the host shows the item name).
