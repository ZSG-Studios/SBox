# Parties: `darkrp/parties.json`

Parties role. Code in [Modules/Parties](../../Code/Roleplay/Modules/Parties); the keys are read by
[PartyPolicy.cs](../../Code/Roleplay/Configuration/PartyPolicy.cs). Design: [Parties.md](../Parties.md).

Players form parties (create, invite, accept, leave, kick, promote, disband) that persist across reconnects and
server restarts, keyed by account. Each player also keeps a saved permission list: who may use their physics gun,
tools, props, doors and vehicles. Party members can get a chosen permission set automatically.

## Loading

- The file lives in the server's data folder as `darkrp/parties.json`. With no file, the defaults below apply.
- Every key is optional. A key you leave out keeps its default.
- Unknown keys, duplicate keys and out-of-range values reject the whole file. The server keeps the settings it had and logs why.
- `rp_parties_reload` (server console, admin) reloads this file.
- Deleting the file after a custom one was loaded is refused. To go back to the defaults, save `{}`.

## Keys

| Key | Default | Range | Meaning |
|---|---|---|---|
| `Enabled` | `true` | true/false | Turns parties and saved permissions on or off. Off: no party actions, and no saved permission is honoured (records stay on disk). |
| `MaxMembers` | `6` | 2–32 | Members per party, the leader included. Open invites count toward it. Lowering it never removes members. |
| `InviteSeconds` | `60` | 10–600 | How long an invite stays open. |
| `MaxOpenInvites` | `6` | 1–32 | Open invites one party may have at once. |
| `MembersGetPermissions` | `true` | true/false | Members give each other the party's permission set (the leader picks it). Each member can opt out on the Party page. |
| `DefaultPartyPermissions` | `["Physgun","Tool","Use"]` | list | The set a new party starts with. Names: `Physgun`, `Tool`, `Use`, `Doors`, `Vehicles`, `Delete`, `Duplicate`. |
| `FriendlyFire` | `true` | true/false | `false`: members of one party can't damage each other with weapons. Self-damage, props and vehicles are unaffected. |
| `MaxGrantRows` | `32` | 0–128 | Players one account may list in its permission list. 0 allows only party and friends grants. |
| `MaxFriends` | `64` | 0–256 | Players one account may keep on its friends list. |
| `RequestIntervalMs` | `250` | 0–5000 | Least time between two party requests from one player, in milliseconds. |

## What each permission reaches

| Permission | Reaches |
|---|---|
| `Physgun` | Picking up, moving and freezing the owner's props with the physics gun. |
| `Tool` | Tool, context-menu and wiring actions on the owner's props. |
| `Use` | Using the owner's props. |
| `Doors` | Opening, locking and unlocking doors of property the owner holds, like a co-owner. |
| `Vehicles` | Entering and driving the owner's vehicles. |
| `Delete` | Removing the owner's props. |
| `Duplicate` | Copying the owner's props with the duplicator. |

Each system applies its permission once its owner wires it; see the table in [Parties.md](../Parties.md).

## Storage

Parties: `drn_parties/party/<id>/<revision>.json`. Permission lists: `drn_parties/grants/<SteamID64>/<revision>.json`.
Every change writes a new revision; the newest three are kept. A newest file that doesn't parse leaves that party or
list out (logged at start) rather than rolling it back; fix or remove that file by hand. Invites are not saved.

## Example

[parties.example.json](parties.example.json): bigger parties, doors shared with the party, no friendly fire.
