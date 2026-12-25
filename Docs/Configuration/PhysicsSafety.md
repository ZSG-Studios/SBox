# World pickups and Safeguard

DarkRP Next manages the lifetime, merging, speed and pickup triggers of dropped cash and inventory. Prop safety (no prop damage, ghosting, anti push, surf and climb, lag guard, throw and pickup limits) is done by Buildkit | Safeguard, which the game depends on.

## Pickup settings

Keep `darkrp/physics-safety.json` for world pickups. The pickup fields and `Enabled` still apply. The game ignores former prop options in mixed files. Unknown keys, duplicates and invalid pickup values fail validation. The host keeps its last good settings. Run `rp_pickups_reload` as an administrator after edits. See [defaults](physics-safety.example.json) and [limits](physics-safety.schema.json).

## How Safeguard is connected

- `Assets/safeguard` is a copy of the Buildkit addon, fetched by `Tools/Sandbox/Get-Addons.ps1`. Do not edit it here.
- The host adapter is `Assets/drn/Server/DrnBuildkit.server.csx`. It binds `DrnSafeguardBridge`, which applies the settings and answers Safeguard's sharing questions.
- `Assets/drn/Shared/DrnBuildkitTags.csx` gives Safeguard DarkRP's tags on host and client: `drn_ghost`, `drn_pickup`, `drn_fixture` and `drn_fixture_pass`.
- DarkRP keeps the lifetime and inventory of its own cash and item drops.
- Prop sharing from the C menu goes through Safeguard. A saved party Tool right or a business's own interior can also allow an action, but never on city objects or paid builds. Until the adapter is bound, sharing answers "Safeguard is not ready."

Prop safety values are set in `darkrp/safeguard.json`: see [Safeguard settings](Safeguard.md). Sharing time and recipient limit come from `darkrp/settings.json`.

Not checked here: whether the packaged release carries the Safeguard addon, or whether a standalone server needs it installed separately.
