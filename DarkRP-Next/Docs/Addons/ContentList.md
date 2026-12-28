# Addon content list and replacements

## Listing what the server sees

`rp_addons [kind]` lists the addon content the dedicated host can see right now. It needs the `drn.admin.view` staff capability, and the answer arrives in your private reply (at most 60 lines; narrow it with a kind).

| Kind | What |
|---|---|
| `job` | Jobs from `.drnjob` packs and compiled modules |
| `product` | Products from `.drngood` packs and compiled modules (everything that exists, not only what the shop sells) |
| `vehicle` | Vehicle models (`.drnveh`) |
| `noticeboard` | Noticeboards (`.drnboard`) |
| `law` | Law templates (`.drnlaw`) |
| `proposal` | Civic proposals (`.drnpoll`) |
| `property` | Property groups (`.drnprop`), shown as `map/group` |
| `agenda` | Job agendas (`.drnbrief`), by job |

Each line reads `kind · id · name · mounted|compiled`. A catalogue the game would reject as a whole (one bad entry, a clash, an unapproved replacement) shows as one line: `kind · rejected: <reason>`. Fix the pack or the approval file, then reload the content as usual.

Compiled modules and staff tools read the same list with `Rp.Addons.GetAll()` or `Rp.Addons.GetAll(kind)` (host only): `AddonContentRow(Kind, Id, Name, Source, Error, Pack)`, with `Enabled` and a one-line `Detail`. `Pack` is the top asset folder of a mounted entry's resource, so staff can see which pack a clashing ID came from; it is null for compiled entries and rejected catalogues. The command shows it in place of "mounted".

The editor dev session doesn't answer `rp_addons`; use a dedicated host.

## Replacing another addon's content

Two mounted packs that use the same ID make that catalogue fail, so one pack never silently overrides another. To replace an entry on purpose:

1. **The replacing pack** sets `Replaces` on its resource to that same ID, for example a `.drnjob` with `JobId` `harbor.dock_worker` and `Replaces` `harbor.dock_worker`.
2. **The server owner** approves it in `darkrp/addons/replacements.json`:

   ```json
   { "Approved": [ "job:harbor.dock_worker" ] }
   ```

Then the declaring entry wins, and the other one is left out.

Rules:

- **Kinds:** `job`, `product`, `vehicle`, `noticeboard`, `law` and `proposal`.
- **What can be replaced:** only another mounted entry. Built-in content (`drn.citizen`, `drn.courier`) and compiled registrations can't be replaced.
- **Exactly two entries:** exactly two mounted entries may share the ID, and only one of them may declare `Replaces`. Anything else still rejects the catalogue: three entries, both declaring, nothing to replace, or `Replaces` naming a different ID.
- **No approval:** without an approval, the catalogue is rejected and `rp_addons` says why.
- **Bad approval file:** a missing file approves nothing. A malformed file (anything other than `Approved` with `kind:pack.id` strings, at most 256) approves nothing, and `rp_addons` shows its error.
- **Clients:** a client previews metadata from the declaration alone. The host decides.
