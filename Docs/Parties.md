# Parties and persistent permissions

Owner: Parties (`Modules/Parties`, `Configuration/PartyPolicy*`, `Client/Interface/Pages/Party`, `Docs/Configuration/Parties.md`).
User decision 2026-12-18: parties that persist across reconnects and restarts, and build permissions a player grants that are saved per account.

## What exists today (survey)
- **Protection** (`Modules/PropProtection`): a scene-local ownership ledger. `PropShares` holds per-object, per-recipient grants for `AxisLocks` and `Collisions` only, timed (`PropShareSeconds`) and session-bound; `TrustedBuilders` holds owner→builder grants for the same two actions, cleared on disconnect. Nothing is on disk. `PropProtection.Can( actor, target, action )` is the one decision every build path asks (and `DrnPropGuard` asks it for physgun grabs).
- **Sandbox tools**: Sandbox tools, the remover and the inspector use `Ownable.HasAccess` (owner, admin or host). The user approved a Sandbox hook (Sandbox Core v2 lands it, Protection v2 adds the listener); until then account grants reach the physgun (through `DrnPropGuard`) and DarkRP Next's own build actions.
- **Property** (`Modules/Property`): per-title co-owners with `Use` and `Lock`, persisted with the title. Changing them is an aimed, confirmed command.
- **Persistence pattern**: Business writes create-only revisions (`drn_business/<id>/<rev>.json`) and loads the newest; a newer file that does not parse makes that record unavailable instead of rolling back. Parties copies this.

## Model
### Party record (`drn_parties/party/<id>/<rev>.json`)
`Id` (`p` + 12 hex), `Name` (1–24 plain chars), `Leader` (SteamID64), `Members` (SteamID64 + last known name, joined unix), `Permissions` (the party set, flags below), `Revision`, `Created`.
- Size cap `MaxMembers` from config (leader counts). One party per account.
- Offline members stay members. Online state is computed live, never stored.
- Disbanded parties write a final revision with `Disbanded: true` and are skipped at load.

### Invites (memory only)
`(party, target, from, expires)`, expiry `InviteSeconds`. At most one open invite per target per party, at most `MaxOpenInvites` per party. Target must be online and not in a party. Accept, decline. Lost on restart by design.

### Actions
Create, Invite, Accept, Decline, Leave, Kick (leader), Promote (leader hands over), Disband (leader), Rename (leader), SetPartyPermissions (leader).
When the leader leaves, the longest-standing member becomes leader; the last member leaving disbands.

### Persistent permissions (`drn_parties/grants/<account>/<rev>.json`)
One grant list per granting account: rows `(Target, Flags)` where target is
- a player (SteamID64),
- `party` (whoever is in my party right now), or
- `friends` (my own friends list, saved in the same file; the page offers online Steam friends to add, but the list is the granter's own choice, so the server never needs to trust a client's friend claims).

Flags (`DrnPartyPermission`, `[Flags]`): `Physgun = 1, Tool = 2, Use = 4, Doors = 8, Vehicles = 16, Delete = 32, Duplicate = 64`. A grant saved earlier keeps its own bits, so nobody gains Delete or Duplicate until the owner ticks them. Max `MaxGrantRows` rows, max `MaxFriends` friends.
Party members automatically get the **party set** (chosen by the leader, default from config `DefaultPartyPermissions`) from every other member unless that member turns `ShareWithParty` off in their own grant file.

**One store:** Parties stores account-level grants; Protection keeps its short, per-object shares (different thing: timed, one object, two actions). Protection does not get a second account store. Protection asks Parties through one read-only seam:

```csharp
// Host only. True when `owner` has given `actor` this permission (direct grant, friends, or party set).
DrnParties.Allows( long owner, long actor, DrnPartyPermission permission )
```
Consumers (each owner adds one `||` in their own check):
| Flag | Asked by | Where |
|---|---|---|
| Physgun | Protection | Parties registers `Api.Rp.Props.SetGrantRule` (asked after owner, admin and per-prop shares; Protection keeps the paid-prop and disconnect vetoes): physgun Edit needs Physgun |
| Tool | Protection | same rule: every tool, context-menu or wiring action (viaTool) needs Tool |
| Use | Protection | use on owned props, when Protection guards it |
| Doors | Server (Property) | `PropertyAccess.Check` treats the title owner's grantees as `CoOwner` for Use and Lock |
| Vehicles | Settings (Vehicles) | owned vehicle enter/drive check |

Restore on join is automatic: grants are keyed by account and loaded at start, so a rejoining player's grants (given and received) apply as soon as their session is ready. Nothing is session-bound.

### Friendly fire
`FriendlyFire` (default `true`, i.e. normal damage). When `false`, a host `Component.IDamageable.IEvents` listener cancels player-on-player damage between members of the same party (not self-damage, not props, not vehicles).

### Refusals (`DrnPartyRefusal`, shown with `DrnPartyText.Reason`)
None, Unavailable, Disabled, Busy (rate limit), NotInParty, AlreadyInParty, NotLeader, PartyFull, NoInvite, InviteExpired, PlayerOffline, PlayerInParty, Self, BadName, NotMember, InviteLimit, GrantLimit, FriendLimit, BadTarget, AlreadyInvited.
Every request carries ids and small integers only; the host resolves the actor from `Rpc.Caller`, needs a ready profile, and applies `RequestIntervalMs` per caller.

### Config (`darkrp/parties.json`, `PartyPolicy`)
`Enabled` (true), `MaxMembers` (6, 2–32), `InviteSeconds` (60, 10–600), `MaxOpenInvites` (6), `MembersGetPermissions` (true), `DefaultPartyPermissions` (["Physgun","Tool","Use"]), `FriendlyFire` (true), `MaxGrantRows` (32), `MaxFriends` (64), `RequestIntervalMs` (250). Docs: `Docs/Configuration/Parties.md`, example `parties.example.json`. Reload: `rp_parties_reload` (admin).

## Wire and client API
`GameManager.Parties.cs` (Shared): `RequestPartyRead`, `RequestPartyAct` host RPCs; replies `ReceivePartyState` (my party, members with online flag, leader, party set, my open invites, my grants and friends) and `ReceivePartyResult` (request, action, refusal). Client: `GameManager.LocalParty`, `LocalPartyInvites`, `LocalGrants`, event `LocalPartyChanged`, `PartyResultReply`. `GameManager.LocalPartyPins()`: other members' visible pawns with position (City map pins, 333aac5). Server API for other modules: `DrnParties.Allows`, `DrnParties.PartyOf( account )`, `DrnParties.MembersOf( account )` (party chat, HUD), `DrnParties.SameParty( a, b )`.
Dev session (`GameManager.Parties.Dev.cs`, `#if !SERVER`, inert outside `DrnDevSession.Active`): an in-memory party with the local player and two test members (one offline), an open invite toggle, and the grant list; `rp_dev_party <leader|invite|member|full> <0|1>`.

## UI
`Client/Interface/Pages/Party/DrnPartyPage.razor` (rail id `party`): header "Party"; body is either "Create a party" + open invites, or the member list (online dot, leader mark, Kick/Promote for the leader, Leave), an Invite picker of online players, and the permissions grid (rows: Party, Friends, each player grant; columns: Physgun, Tool, Use, Doors, Vehicles, Delete, Duplicate; check marks, selection never resizes). Long explanations go in Help.

## Asks to other roles
- Protection v2: done, ecf9cec (`SetGrantRule` seam; Parties registers the rule at host start).
- Server v2: Property doors (`Doors`) and a party chat hook (`/p`), using `DrnParties.MembersOf`.
- Settings v2: Vehicles (`Vehicles`), optional rebindable party key (open the Party page), config doc index row.
- HUD v2: party member list card (names, online, health if public) and a party mark on look-at; no floating markers.
- The party state also carries each online member's carried cash (`DrnPartyMember.Cash`, never the bank), to that party only; gone on leave or kick.
- Scoreboard v3: party tag on members of my party.
- Client UI v2: rail entry `party` → `DrnPartyPage`.
- QA v2: tests for persistence round trip, grant restore on join, size cap and refusals (pure classes: `PartyBook`, `PartyGrants`, `PartyPolicy.Parse`).
