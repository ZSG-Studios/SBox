# Processing recipes

Processing stations (a workbench, a stove) turn items a player carries into another item after a short wait. `darkrp/processing-recipes.json` in server DATA ([schema](processing-recipes.schema.json), [example](processing-recipes.example.json)) lists the recipes. The module switch `Processing` (on by default) turns processing off.

Without the file, two built-in recipes apply, both at a `stove`:

| Recipe | Takes | Gives | Time |
| --- | --- | --- | --- |
| `drn.sandwich` | 1 bread, 1 apple | 1 sandwich | 20 s |
| `drn.burger` | 1 bread, 1 sandwich | 1 burger | 30 s |

A file replaces the built-in list completely; `[]` means no recipes. Each recipe has:

- `Id`: unique, 1–64 characters: a lowercase letter or digit, then lowercase letters, digits, `_`, `.` or `-`.
- `Station`: the `Kind` set on a DarkRP Next Processing Station in the map (1–32 lowercase letters, digits, `_` or `-`), such as `workbench` or `stove`. A recipe whose kind no station has is never offered.
- `Inputs`: 1–4 different items (`pack.product`), each 1–64 units. They're taken when the player starts.
- `Output` and `OutputQuantity`: the item given when done, 1–64 units.
- `Seconds`: 1–3600. The player stays near the station until it's done.
- `Jobs` (optional): up to 16 job IDs allowed to use the recipe. Leave it out, or use `null` or `[]`, for anyone.

Keep a recipe's output worth about what its inputs cost, or players can turn shop stock into profit. Items must exist on the server (built-in products or approved addon products) for players to own them.

Apply edits with `rp_processing_recipes_reload` on the host. New starts use the new list; processing already running finishes as started. An invalid file is refused whole and the last good list stays (the built-in recipes at first); the host log names the recipe and the rule it breaks.
