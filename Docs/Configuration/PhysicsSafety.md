# World pickups and Safeguard

DarkRP Next manages the lifetime, merging, speed and pickup triggers of dropped cash and inventory. It no longer supplies player prop ghosting, anti-push, anti-surf, anti-climb, throw limits, prop damage filtering, fixture protection or performance guards. Those features belong to Buildkit | Safeguard. A standalone DarkRP server does not gain them just by installing the updated game.

## Existing server files

Keep `darkrp/physics-safety.json` for world pickups. The pickup fields and `Enabled` still apply. The game ignores former prop options in mixed files. Unknown keys, duplicates and invalid pickup values fail validation. The host keeps its last good settings. Run `rp_pickups_reload` as an administrator after edits. See [defaults](physics-safety.example.json) and [limits](physics-safety.schema.json).

## Future adapter

Configure Safeguard separately. Its compiled host API lives under `Buildkit.Safeguard`. Configure the same tag mapping on host and client before the first scene. Map ghost, fixture, fixture pass and pickup to `drn_ghost`, `drn_fixture`, `drn_fixture_pass` and `drn_pickup`. Use the scene's city lock for the map fixture predicate. Leave registered DarkRP drops under the game’s lifecycle so they cannot expire or merge twice. The current game has no Safeguard dependency and the sharing UI remains disconnected.
