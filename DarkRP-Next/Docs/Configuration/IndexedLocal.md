# Indexed local policy rehearsal

**Test only.** Use a fresh in-memory fixture with disposable profiles A and B. Keep all paths below relative to the fixture's private DATA root. Never copy personal saves, production assignments or populated test files between environments. This procedure does not launch a server. The [one-PC runbook](../QA/Runbook.md#one-pc-indexed-local-clients-qa-131) covers separate runtime qualification, containment and host identity checks.

## Minimum inputs

| Fixture path | Initial contents | Check |
| --- | --- | --- |
| `darkrp/settings.json` | `{}` with no map override | Characters, Moderation and PropProtection enabled. Default sharing lasts 600 seconds with up to eight recipients per prop. |
| `darkrp/moderation-roles.json` | `{}` | No grants. For a reload, require `Moderation assignments loaded.` from the host's `rp_staff_reload`. |
| `darkrp/staff-messages.json` | [Enabled fixture](staff-messages.enabled.json) only during message checks | Apply with `rp_staff_messages_reload` on the host. Require `Staff messaging policy loaded.` This enables the policy without granting access. |

## Indexed pair

Use positive local indices 1 and 2. Verify two different current connections and two distinct ready non-admin profiles. Keep each index stable across reconnect. The indices themselves are never account IDs.

- **Roles and messages.** The installed engine's deterministic local account values exceed the public individual desktop range enforced by [ReadAccount](../../Code/Roleplay/Configuration/ModerationRoles.Server.cs). The [schema](moderation-roles.schema.json) checks string shape only for this distinction. In scratch, assign A only `drn.staff.message` and B only `drn.reports.read` in separate roles. Try each assignment alone and both together. Expect the role loader to reject every candidate, retain the initial empty grants and privately deny each staff submission. A failed reload can preserve older privileges, so always begin with a confirmed empty policy.
- **Prop sharing.** With two props owned by A, verify B cannot change either. On just the first prop, use **Share prop → B → Allow or renew axis locks**. Verify B can change only its axis locks. Collisions, general edits and the second prop remain denied. Reconnect B before expiry. Only the replacement connection should retain that right. Choose **Revoke axis locks** for the current B and verify both props deny access again. Avoid trusted-builder delegation.

## Positive role control

In a separate synthetic fixture use two distinct valid-format test accounts, as in the [staff checks](../../ServerTests/Contracts/Civic/Staff.cs). Keep all memberships in memory. Use two role objects with one quoted member each and one exact capability per role. Give A only staff messaging and B only report reading. Verify A receives its own staff message, B receives none and B's submission is denied privately. Neither account may resolve reports, read audits or perform custody actions.

Swap the two memberships in one complete reload. Repeat with recipients reversed. A rejected indexed replacement must retain the previous assignments. Reconnect the sender and check that the departed connection loses access. Reset roles to `{}` and verify both submissions fail. Reset message policy to `{}` and confirm both reloads succeeded before retiring the fixture. Deleting an enabled [message policy](StaffMessages.md) can leave it active.

Positive staff delivery with indexed identities remains unavailable under the current loader. Keep authenticated identity checks, recipient visibility and clean Workshop qualification separate from these simulations.
