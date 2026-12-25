# Turrets

Only high-level admins may place a Kestrel turret. To open it to others, put `darkrp/turrets.json` in the server's data folder ([example](turrets.example.json)):

| `WhoMayPlace` | Who may place one |
| --- | --- |
| `"admins"` | High-level admins only (default). |
| `"everyone"` | Every player. |
| `["drn.police"]` | Players in these jobs (job IDs). Admins always may. |

- Read when the server starts and on `rp_settings_reload`. A mistake is reported in the server log and leaves turrets to admins; a file that isn't JSON keeps the choice already in force.
- The server checks every turret, however it is made: Q menu, Circuit, a paste or a copy. A refused one is removed at once.
- Turrets that already stand stay after a job change or a change of this setting.
- A turret has 250 health and can be destroyed, also with `PropsTakeDamage` off. Other props stay as protected as before.
- While its owner is in custody a turret is off and lets go of its gun.
- A gun from an owned item or a job is lent to the turret: it stays the owner's, each weapon can be on one turret at a time, and it comes back when it is taken off, the turret is destroyed or the owner is released.
- Placing, refusals and kills are in the staff log under the turret owner's name.
