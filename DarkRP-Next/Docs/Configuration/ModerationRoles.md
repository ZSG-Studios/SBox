# Server moderation roles

The optional file `darkrp/moderation-roles.json` belongs in the dedicated server’s `FileSystem.Data`. Start with `{}` or the [unassigned example](moderation-roles.example.json). Both grant nothing. Keep populated files and backups private. Never place account IDs in shared assets, map overrides, logs or public examples.

Dedicated scenes load assignments at startup. After editing, run `rp_staff_reload` on the dedicated host. Invalid files leave the previous successful assignments in effect. On first load, failure grants nothing. Removing the file and reloading clears all grants. Verify the success log before relying on a revocation.

Compiled server code checks `DarkRPNext.Api.Rp.Server.HasStaffCapability(actor, capability)` with the connection resolved by the server. Check each required capability at the point of use, including after a delay. Never send the assignments to clients.

For disposable QA profiles, see the [indexed local policy rehearsal](IndexedLocal.md). Indexed accounts fail the production membership range check even when the schema accepts their strings.

## Assign the smallest role

Each top-level key is a role name matching `[a-z][a-z0-9_]{0,31}`. Each role needs exactly two arrays, `Members` and `Capabilities`. Empty arrays are valid. Role names carry no privileges, including names such as `admin`. No role is automatic, inherited or assigned from a job, display name, group or host status.

1. Pick only the capabilities required for a specific task. For example, the reviewer in the sample can check report contents but cannot resolve a report.
2. On the private server, add each verified SteamID64 as a quoted string to exactly one role’s `Members` array. Use 17 ASCII digits for a public individual desktop account with a nonzero account number. The loader rejects numbers, aliases, whitespace, leading zeros, signs and non-individual identifiers. A format check does not establish who owns an account.
3. To change a member’s permissions, move the account to the intended role in one edit. If a person needs two capabilities, define a role containing both. Duplicate membership anywhere rejects the entire file. Role and array order never decide priority.

## Supported capabilities

| Exact ID | Scope |
| --- | --- |
| `drn.reports.read` | Read report details |
| `drn.reports.resolve` | Mark a report resolved |
| `drn.staff.message` | Send or receive [staff messages](StaffMessages.md) |
| `drn.audit.read` | Read audit history |
| `drn.custody.detain` | Explicit permission check for a future detention request |
| `drn.custody.release` | Explicit permission check for a future release request |
| `drn.admin.view` | Open the staff page (Staff Admin) |
| `drn.groups.manage` | Manage staff groups from the staff page |
| `drn.spectate` | Spectate a player |
| `drn.freecam` | Use the staff free camera |
| `drn.diagnostics` | Read server diagnostics on the staff page |
| `drn.settings.live` | Change the [live settings](README.md#live-settings-from-the-staff-page) from the staff page |
| `drn.map.manage` | Staff map tools |
| `drn.map.cleanup` | Clean up the map from the staff page |
| `drn.players.lookup` | Look up a player on the staff page |
| `drn.sanctions.warn` | Warn a player |
| `drn.sanctions.mute` | Mute a player |
| `drn.sanctions.kick` | Kick a player |
| `drn.sanctions.ban` | Ban a player |

Every check uses one explicit ID. Resolving a report does not imply permission to read it. If an operation needs both, require both. Wildcards, prefixes, case variants, unknown IDs, duplicate grants and extra fields are rejected. No capability changes roles, edits the file or grants engine administrator rights.

## Custody permissions

The unassigned example separates intake and release. Granting either ID leaves the other denied. If one account needs both, list both IDs in its single role. Neither grant includes report access, audit access or staff messaging. Existing staff grants and job titles confer neither custody permission.

The host checks `Modules.Moderation` when resolving a capability. Disabling it denies both checks without removing the assignments. Re-enabling it can restore access to the last accepted grants. To revoke permanently, remove the grant or member and confirm a successful `rp_staff_reload`, even if Moderation is currently disabled.

Both manual actions also require [Custody and Characters](CustodyPolicy.md#manual-custody-checks). The role lookup itself remains independent of those two switches. Assigning them starts no timer, moves no player and enables no custody command. The [duration policy](CustodyPolicy.md) controls only a proposed time limit.

## Preview assignment changes

Run `rp_staff_preview` in the dedicated host console before `rp_staff_reload`. The preview compares the proposed file with the last accepted assignments and reports counts without member IDs or role names. Each account counts once for any gains and once for any losses. Replacing report reading with staff messaging adds one to both counts. Renaming a role without changing its grants adds neither.

Use `rp_staff_preview_capability <capability>` to inspect a single grant. For example, `rp_staff_preview_capability drn.reports.read` shows how many accounts hold report reading now, how many would hold it after reload, and how many would gain or lose it. Moving the grant from one person to another leaves the total unchanged but shows one gain and one loss.

Enter the exact lowercase capability. Wildcards and unsupported values are rejected before file access. The host validates the entire proposed file even for a single grant. An error in another role prevents the preview from reporting partial counts.

The upcoming dedicated host command `rp_staff_preview_member <SteamID64>` compares one account against the same complete file. Enter the exact 17-digit individual SteamID64 privately. The summary lists gained and lost capability IDs separately in ordinal order. It omits unchanged grants, the account ID and role names. A role rename with identical permissions shows `none` in both lists. If the file is absent, the loss list includes every current grant for that account.

An invalid account stops the lookup before the host reads the file. A malformed file returns a redacted error without a partial comparison. Applying a change still requires `rp_staff_reload`, which replaces assignments for the entire server.

An absent file warns that reloading would clear all assignments. An empty object has the same effect. Only accounts with at least one current capability count as losing access. If the preview fails, correct the file and preview again. The preview leaves current access unchanged. Reload reads the file again, so repeat the preview if you edit it.

## Validate, remove and recover

Check the [schema](moderation-roles.schema.json) locally. For the public example, run this from the project root in PowerShell 7.

```powershell
Get-Content Docs/Configuration/moderation-roles.example.json -Raw | Test-Json -SchemaFile Docs/Configuration/moderation-roles.schema.json
```

The server also checks account type and range, repeated JSON keys and membership across roles. Remove an account from `Members` to revoke its grants. Removing a role revokes every assignment in it. A successful reload replaces the whole policy. An absent file or `{}` clears all assignments.

**A failed reload can leave previous access active.** Malformed JSON, a blank file, invalid entries or a storage error reject the candidate. On first failure nobody has access. Later failures retain the last valid policy. Correct the file, reload and verify denial before treating a revocation as complete. If revocation is urgent, keep affected operations unavailable until the new policy is confirmed.

## Server integration and QA

Keep one server-owned `ModerationRoles` instance. Call `TryReload(out var error)` on the game thread. A false result means no replacement occurred. The diagnostic omits member IDs. Use `Has(account, capability)` with the current verified connection’s Steam ID and a capability chosen by server code. Recheck immediately before acting and after reconnect. Never use client-supplied account IDs as proof of identity or cache grants in a session.

Use synthetic accounts in isolated storage for these cases.

- Load the example. All checks must deny. Assign one reviewer and verify only that account passes `drn.reports.read`. Check another account, a wildcard query and each unrelated capability.
- Reverse role order and array order. Expect identical grants. Repeat the member in another role, repeat a field or add a wildcard. Each must reject the entire candidate without exposing an ID.
- Move the reviewer to dispatcher. Expect report access to stop and staff messaging to work. Force a read failure while removing the member. Expect the previous grant to remain until a corrected reload.
- Remove the member, reload and reconnect. Expect denial. Repeat with `{}` and an absent file. Verify the loader never writes files or changes engine permissions.
