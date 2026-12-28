# Publish resources: what the package would leave out (2026-12-23)

`darkrp_next.sbproj` has `PublishUsedAssetsOnly`. The engine publisher ships only the configured scenes, `ProjectSettings` references, `Resources` rules, `resources/` folders and their dependencies. **A path named only in code is not included** (engine `sbox-publishing` skill and `PackageManifest.Reachability.cs`).

Read only: this is a text-reference walk of the source assets, not the publisher. Confirm with `sbox-cli` `publishing_preview` in the editor. Nothing was changed or published.

## Missing for held patches (add when the patch lands)

- `manholes/manholes.patch`: `models/drn/street/manhole_apron.vmdl`, `manhole_frame.vmdl`, `manhole_lid.vmdl` (the untracked folder `Assets/models/drn/street/`).
- `daybreak/flat-props.patch`: `spawnlists/drn/kitchen_bath.spawn`, `lights_tech.spawn`, `doors_fences.spawn`, `ornaments.spawn`, `signs_street.spawn`. Only `decor.spawn` is listed.
- No held patch edits the `Resources` list itself.

## Already missing in the tree: 126 assets named in code

- `darkrp/property/downtown/keys.prefab`
- `entities/balloon/sounds/balloon_pop.sound`
- `entities/camera/camera_entity.prefab`
- `entities/particles/emitter/fx_energy_orb.prefab`
- `entities/sents/lights/bulblight.prefab`
- `entities/sents/lights/spotlight.prefab`
- `entities/sents/tv/materials/tv_crt_screen.vmat`
- `entities/thruster/sounds/thruster_basic.sndef`
- `entities/trails/line_electricbeam.vmat`
- `entities/trails/line_thickbeam.vmat`
- `hydraulics/metal_tile_01.vmat`
- `hydraulics/metal_tile_line.vmat`
- `hydraulics/tool_balljoint.vmdl`
- `hydraulics/tool_engine_spring_1m.vmdl`
- `hydraulics/tool_hook.vmdl`
- `hydraulics/tool_hydraulic.vmdl`
- `hydraulics/tool_suspension_base.vmdl`
- `hydraulics/tool_winch.vmdl`
- `materials/construction/steel/steel.vmat`
- `materials/construction/tiles/generic_tiles.vmat`
- `materials/drn/door/cell_bars.vmat`
- `materials/drn/door/flush_steel.vmat`
- `materials/drn/door/manhole.vmat`
- `materials/drn/door/roller_groove.vmat`
- `materials/drn/door/roller_wood.vmat`
- `materials/drn/window/frame.vmat`
- `materials/drn/window/glass.vmat`
- `materials/drn/window/glass_clear.vmat`
- `materials/drn/window/interior.vmat`
- `materials/effects/duplicator_override.vmat`
- `materials/effects/duplicator_override_downloading.vmat`
- `materials/effects/duplicator_override_other.vmat`
- `materials/effects/mount_fallback.vmat`
- `materials/game/wheel_dir.vmat`
- `models/drn/atm/atm.vmdl`
- `models/drn/cash/cash_bundle.vmdl`
- `models/drn/comms/bulletin_board.vmdl`
- `models/drn/comms/mailbox.vmdl`
- `models/drn/store/counter.vmdl`
- `models/drn/store/lot_bollard.vmdl`
- `models/drn/store/lot_sign.vmdl`
- `models/drn/store/shelf.vmdl`
- `models/drn/vehicles/ambulance.vmdl`
- `models/drn/vehicles/service_van.vmdl`
- `prefabs/drn/npc/outfit_clerk.prefab`
- `prefabs/drn/npc/outfit_dispatcher.prefab`
- `prefabs/drn/npc/outfit_doctor.prefab`
- `prefabs/drn/npc/outfit_mechanic.prefab`
- `prefabs/drn/npc/outfit_paramedic.prefab`
- `prefabs/drn/npc/outfit_resident.prefab`
- `prefabs/drn/vehicles/ambulance.prefab`
- `prefabs/drn/vehicles/service_van.prefab`
- `prefabs/engine/player.prefab`
- `shaders/builder_overlay.shader`
- `shaders/hud_composite.shader`
- `shaders/hud_glow.shader`
- `shaders/postprocess/sniper_scope.shader`
- `shaders/snap_grid.shader`
- `sounds/drn/atm/close.sound`
- `sounds/drn/atm/open.sound`
- `sounds/drn/door/knock.sound`
- `sounds/drn/door/lock.sound`
- `sounds/drn/door/locked.sound`
- `sounds/drn/door/manhole_close.sound`
- `sounds/drn/door/manhole_open.sound`
- `sounds/drn/door/metal_close.sound`
- `sounds/drn/door/metal_close_end.sound`
- `sounds/drn/door/metal_knock.sound`
- `sounds/drn/door/metal_open.sound`
- `sounds/drn/door/roller.sound`
- `sounds/drn/door/roller_long.sound`
- `sounds/drn/door/unlock.sound`
- `sounds/drn/door/wood_close.sound`
- `sounds/drn/door/wood_close_end.sound`
- `sounds/drn/door/wood_open.sound`
- `sounds/flatline.sound`
- `sounds/ui/ui.hover.sound`
- `sounds/ui/ui.spawn.sound`
- `sounds/ui/ui.undo.sound`
- `sounds/vehicles/buggy/horn.sound`
- `sounds/water_enter.sound`
- `sounds/water_exit.sound`
- `sounds/weapons/ammo_pickup.sound`
- `sounds/weapons/gun_pickup.sound`
- `textures/drn/map/downtown_overview.png`
- `ui/drn/downtown.png`
- `ui/drn/downtown-arrival.png`
- `ui/drn/weapons/ar_4_icon.png`
- `ui/drn/weapons/crowbar_icon.png`
- `ui/drn/weapons/physgun_icon.png`
- `ui/drn/weapons/sg_5_icon.png`
- `ui/drn/wordmark.png`
- `ui/hud/bg-digit1.png`
- `ui/hud/bg-digit2.png`
- `ui/hud/bg-digit3.png`
- `ui/weapons/ar_4_icon.png`
- `ui/weapons/camera_icon.png`
- `ui/weapons/crowbar_icon.png`
- `ui/weapons/fists_icon.png`
- `ui/weapons/grenade_icon.png`
- `ui/weapons/heritage__45_icon.png`
- `ui/weapons/ironwood__357_icon.png`
- `ui/weapons/m700_icon.png`
- `ui/weapons/melee/bayonet_01.png`
- `ui/weapons/melee/trench_knife_01.png`
- `ui/weapons/physgun_icon.png`
- `ui/weapons/sg_5_icon.png`
- `ui/weapons/spaghelli_m4_icon.png`
- `ui/weapons/toolgun_icon.png`
- `ui/weapons/up_45_icon.png`
- `vehicles/buggy/buggy.prefab`
- `weapons/camera/camera.prefab`
- `weapons/colt1911/colt1911.prefab`
- `weapons/crowbar/crowbar.prefab`
- `weapons/m4a1/m4a1.prefab`
- `weapons/physgun/effects/freeze.prefab`
- `weapons/physgun/effects/unfreeze.prefab`
- `weapons/physgun/physgun.prefab`
- `weapons/physgun/physgun_beam.vmat`
- `weapons/physgun/physgun-screen.vmat`
- `weapons/police/baton.prefab`
- `weapons/police/handcuffs.prefab`
- `weapons/toolgun/effects/beam-success.vmat`
- `weapons/toolgun/toolgun.prefab`
- `weapons/toolgun/toolgun-screen.vmat`
- `weapons/usp/usp.prefab`

## Proposed rules to add to `Resources` (`*` also matches subfolders)

```
spawnlists/drn/*.spawn
models/drn/*.vmdl
materials/drn/*.vmat
sounds/*.sound
sounds/*.sndef
prefabs/*.prefab
weapons/*.prefab
weapons/*.vmat
entities/*.prefab
entities/*.vmat
entities/*.sound
entities/*.sndef
hydraulics/*.vmdl
hydraulics/*.vmat
materials/effects/*.vmat
materials/game/*.vmat
materials/construction/*.vmat
shaders/*.shader
vehicles/*.prefab
darkrp/*.prefab
ui/drn/*.png
ui/weapons/*.png
ui/hud/*.png
textures/drn/*.png
```

These cover every path above. They replace the single `spawnlists/drn/decor.spawn` line. Broad rules pull a few dev-only items (dev-session weapon, theme gallery icons).

## Gap in the release checks

`Tools/Release/Test-PublishResources.ps1` (and the package dry run) now fails on such paths. It cannot see paths built at run time or written without an extension.
