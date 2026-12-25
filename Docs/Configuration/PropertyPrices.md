# Property prices by map

Use prices to show players one configured amount for every door in a group. **Property sales are inactive.** A price cannot create a title, reserve a group, charge a player or establish vacancy.

## Prepare the launch map

1. Confirm exactly one loaded map instance has `UseMapFromLaunch` enabled. Match its [normalized ID](README.md#map-selection-and-overrides) to the mounted [group definitions](../Addons/PropertyGroups.md). Package IDs use lowercase. A numeric Workshop ID and a package ID are separate identities.
2. Place one active `PropertyDoorMarker` on the exact object hit by each door collider. Every group door key on this map must appear once. Extra, missing or repeated keys and multiple markers on one object reject the binding.
3. Save the [ClockLane example](property-prices.example.json) under server `FileSystem.Data` as `darkrp/property-prices/drn.old-town.json` only for the matching sample definitions. The pack provides metadata. You supply the map and four markers. For a numeric map such as `4100000001`, use `darkrp/property-prices/4100000001.json` and groups authored for that ID. Keep prices out of public assets.

## Check the file

The [schema](property-prices.schema.json) describes a full replacement for one map. Use exact group IDs, each with two dot-separated parts matching `[a-z][a-z0-9_]{0,31}`. Each entry accepts exactly one field.

| Sample group | Rule | Result at either door |
| --- | --- | --- |
| `clocklane.loft` | `{"Price":12500}` | `Configured price $12500` |
| `clocklane.studio` | `{"Purchasable":false}` | `No listed price` |

Use a plain integer from 1 through 2,147,483,647. The loader rejects quoted amounts, fractions, exponent notation, zero, `{"Purchasable":true}`, combined fields and empty entries. An omitted group also has no listed price. An explicit block still requires a matching group on this map. Check duplicate keys, integer spelling and mounted group membership separately because schema validation alone cannot establish them.

## Compare private copies offline

From the project root in PowerShell 7, run [Compare-PropertyPrices.ps1](Compare-PropertyPrices.ps1) with the map ID, two complete policy files and the proposed group files. Include other maps in the same catalog if applicable. Supply `@()` for no definitions. Use a local file containing `{}` to represent no prices. Both paths must exist. The script reads only the supplied files.

```powershell
$compare = './Docs/Configuration/Compare-PropertyPrices.ps1'
$prices = './Docs/Configuration/property-prices.example.json'
$groups = './Examples/Addons/ClockLane/Assets/clocklane/groups'
$loft = "$groups/loft.drnprop"
$studio = "$groups/studio.drnprop"
& $compare -MapId DRN.Old-Town -Before $prices -Candidate $prices -Definitions $loft,$studio
& $compare -MapId drn.old-town -Before $prices -Candidate $prices -Definitions $loft
& $compare -MapId 4100000001 -Before $prices -Candidate $prices -Definitions $loft,$studio
```

These commands keep the policy unchanged to isolate the effect of the definitions and map. For a real comparison, point `-Candidate` at your proposed replacement.

1. The package ID normalizes to `drn.old-town`. Both groups show `Matched`. The loft is `Priced` at 12,500 and the studio is `Blocked`.
2. Without the studio definition, its unchanged block shows `MissingDefinition` and `BlocksReload = True`. Restore the group's definition or remove the stale rule if retiring the group. A candidate containing only `{"clocklane.loft":{"Price":12500}}` keeps the loft price and marks the studio `Omitted`.
3. The numeric map ID is a different map. Both groups show `MapMismatch`. Do not rename the sample price file to reuse it on that map. Use the correct map's definitions and include only rules belonging to that map.

Check every `BlocksReload` value, even when `Changed` is false. One stale price or block rejects the entire price file. A group on a different map can appear as `MapMismatch` without blocking when its candidate rule is `Omitted`. `Changed` compares only the two policies. `Price` shows the proposed amount even when the candidate fails.

The script expects the four ClockLane fields `GroupId`, `MapId`, `Title` and `DoorKeys`. Duplicate group IDs anywhere, duplicate door keys within a normalized map, malformed definitions and invalid rules stop the comparison before any rows. A clean comparison covers only these files. It cannot verify the launch map, mounted assets, scene markers, live prices or ownership.

## Apply or roll back

The dedicated host attempts binding at scene initialization. Run `rp_property_refresh` on the host after changes or once the map finishes loading. Settings and shop reloads leave these bindings alone.

- For ClockLane alone, expect `Bound 4 property doors on drn.old-town.` A successful refresh with `{}` or a missing file clears all listed prices while retaining valid door bindings.
- On `Property refresh rejected`, the previous snapshot can remain active on the same map instance and ID. Restore the previous file and matching assets, then refresh again. A changed or inactive marker can still fail inspection.
- A replacement map instance, changed ID or ambiguous launch map invalidates previous bindings. With neither active markers nor groups for the map, refresh clears the snapshot. Verify the map and mounts if no success message appears.

To roll back, confirm the current launch map first. Restore its matching group definitions in the addon pack. Restore only the last accepted price policy to `darkrp/property-prices/<normalized-map-id>.json`. If that map previously had no prices, use `{}`. Recheck the candidate against the complete definitions, then run `rp_property_refresh` and verify the host result. After a map change, start from that map’s own backup. The old map’s retained prices cannot supply a rollback for the new map.

## Troubleshoot a rejected refresh

Find `Property refresh rejected on` in the dedicated host log. The warning identifies the normalized map and the failed step. Price file warnings can include the relative DATA path. The server omits rejected values and underlying exception details.

| Warning fragment | What to check |
| --- | --- |
| `Check mounted property group definitions` or `Check the mounted property catalog` | Validate the mounted resources and check for duplicate group IDs across maps. |
| `Match active door markers` | Compare active keys against all groups on the selected map. Check for missing or extra keys and markers sharing one object. |
| `Cannot check` or `Cannot read` | Verify server access to the indicated directory and file. A failed check or read can leave the old price active. |
| `Invalid darkrp/property-prices/` | Check JSON syntax and the [entry rules](#check-the-file), including duplicate keys and integer spelling. |
| `Check that every group` | Match every key to a mounted group on the launch map, including explicitly blocked entries. |

After correcting the cause, run `rp_property_refresh` again. Confirm the bound count and inspect a known door. For support, share the map ID, warning category and expected door count. Keep server files and storage details private.

## Verify inspection and access

With Characters and Property enabled, a connected, spawned player with a ready profile can aim at the marked collider within 110 units of their eyes and enter `rp_property`. Allow at least 0.25 seconds between requests. Expect a private group name, ID and the price label above. A child collider or obstruction can prevent a match. Economy and title history are unnecessary for inspection.

Inspection can succeed even when ownership records are unavailable. A missing title is never treated as vacant. On an existing title, only its owner can [change use or lock access](../PropertyInspection.md#change-access-on-an-existing-title). Removing a price leaves ownership and grants intact.

### Set owner sharing permissions

Use `darkrp/property-sharing.json` under server `FileSystem.Data` for all maps. Keep it separate from per-map prices. The [sharing schema](property-sharing.schema.json) accepts four optional, case-sensitive JSON booleans. An absent file at startup or `{}` allows both grant types and enables both inspection settings.

| Setting | Default | What false blocks |
| --- | --- | --- |
| `AllowUseGrants` | `true` | New `use` grants for the group |
| `AllowLockGrants` | `true` | New `lock` grants for the group |
| `ShowAccessList` | `true` | The owner-only list of shared rights |
| `ShowMyRights` | `true` | The [self-only check](property-sharing.hide-my-rights.json) of your own use and lock rights at the aimed door |

The [hidden-list example](property-sharing.hide-list.json) disables only the owner list. Hiding your own rights summary leaves actual door access and the owner list unchanged. Omitted settings default to true. To keep existing grant restrictions, add `"ShowAccessList": false` to your current object and retain its other fields.

The [use-only example](property-sharing.example.json) permits new use grants and blocks new lock grants. To block both, copy the [restricted-city example](property-sharing.restricted-city.json) to `darkrp/property-sharing.json`. Both grant requests should be refused before a confirmation code is issued. To remove an existing right, follow the revocation steps below.

Door integrations check existing permissions separately with `Rp.Property.CanUse` and `Rp.Property.CanLock`. Each right applies across the group and gives no other permission. Neither lets the recipient grant rights to someone else. The sharing switches leave existing rights and owner revocations intact. They do not activate sales, create titles, operate doors or transfer money.

The [host](../../Code/Roleplay/Modules/Property/Server/PropertyTitleLookup.Server.cs) reads this file during dedicated scene initialization. Start a fresh scene after edits. `rp_property_refresh` updates bindings and prices, while `rp_property_recover` rereads titles. Neither reloads sharing preferences. Invalid or unreadable input at startup blocks both types of new grants. Correct the file and restart the scene. Use explicit booleans to keep restrictions across restarts.

**Owner check.** With Characters and Property enabled and an existing recovered title, use a living owner with a ready profile. Aim directly at a marked door within 110 units of the owner’s eyes for both steps. That distance applies to the door. The recipient can be elsewhere.

1. Enter `rp_access <SteamID64> use grant` with another account’s 17-digit ID. For lock access, replace `use` with `lock`. A grant requires the recipient online with a ready profile at preview and confirmation.
2. Check the private group, account and right. Allow at least 0.25 seconds between requests and enter `rp_access_confirm <code>` on the same door before 30 seconds elapse. A new preview replaces the previous code. If the binding, title or session changes, start again.
3. To remove a right, use `rp_access <SteamID64> use revoke` or `rp_access <SteamID64> lock revoke` and confirm as above. The recipient may be offline. The owner, door and title checks still apply even when both new grant types are blocked.

## Holding limit

Set `MaxProperties` in [settings or the map override](README.md#map-selection-and-overrides) and apply with `rp_settings_reload`. The default is 3 and the accepted range is 0–100. This limit concerns internal acquisition checks. Raising it does not enable purchases.

Count groups owned by the account across the recovered title history, including other maps and unmounted groups. Each group counts once regardless of door count. Use and lock grants do not count. Other pending claims consume capacity too.

For example, an owner with two groups keeps both if the limit drops to one. The account has no room for another group. Zero blocks new reservations for everyone. The cap does not prevent inspection or revoke existing rights.

### Pending reservations and reloads

Each temporary vacancy hold belongs to the exact settings snapshot that authorized it. **Every successful settings reload invalidates pending holds**, even if the JSON is identical, the cap increases or Property is disabled and restored before the next check. A preview or rejected same-map settings reload keeps the existing snapshot. Other checks, including the current price and session, still apply.

The next `IsCurrent` check releases a stale claim. A new request also clears stale claims before checking group and account capacity. Retry with a fresh observation. Disposing an old hold cannot release its replacement. Ownership, grants and balances are unchanged.

## Isolated ClockLane acceptance

Use separate test DATA with the [ClockLane group definitions](../Addons/PropertyGroups.md) and four matching markers. These checks exercise internal helpers. No player purchase command exists.

1. Start with `{}` in `darkrp/settings.json`. For the launch map `drn.old-town`, put the [one-title settings](Maps/clocklane-one-title.json) at `darkrp/maps/drn.old-town.json` and the [existing prices](property-prices.example.json) at `darkrp/property-prices/drn.old-town.json`. These are separate inputs. Changing the settings map cannot bind a different scene. Check the selected map, `MaxProperties = 1` and enabled Property with `rp_settings_status`. Apply settings with `rp_settings_reload` and refresh doors separately with `rp_property_refresh`.
2. In an isolated fixture with a recovered vacant loft, have buyer A reserve `loft_stair`. Buyer B must fail at `loft_balcony`. Both doors resolve to `clocklane.loft` at 12,500. The observation belongs to the exact door and session. The claim covers the group and grants no use or lock rights. Neither studio door can reserve under the supplied block. To test account capacity independently, use a second known vacant group in the journal fixture. An owned title on another map also consumes the only slot.
3. With the first hold pending, substitute the [Property-disabled settings](Maps/clocklane-disabled.json) at the same map path and reload settings. The cap stays at one. Door resolution and owner grant changes must fail. Restore the enabled example and reload without checking the original hold between changes. Buyer B should now be able to reserve the balcony. The old hold must fail and its disposal must leave the replacement intact. Repeat with one successful reload of the identical settings, then with a raised cap. In a separate trial, reject malformed settings on the same map and verify the original claim still blocks buyer B.
4. In a separate owned-loft trial, save a use grant and a lock grant. Compare journal bytes before and after disabling and restoring Property. Access checks should deny while paused and recognize both grants again after restoration. Repeat with the [zero-cap override](Maps/no-new-properties.json). New claims fail at zero while existing rights remain usable.
5. Reject a malformed price refresh on the same map and verify the previous binding still works. A successful refresh replaces the binding even at the same price. Discard earlier observations. Releasing an uncommitted hold must leave title history and profile balances unchanged.

### Purchase readiness gaps

The [vacancy helper](../../Code/Roleplay/Modules/Property/Server/PropertyVacancy.Server.cs) checks Characters and requires a resolvable Property binding. Reserving alone does not check funds or authorize payment. The commit wrapper also requires Economy and a trusted authorization callback. The internal journal relies on its caller to supply a fresh authorized limit at commit. An integration must deny on failed host checks and revalidate the session, target, price, capacity and payment eligibility before settlement.

A missing record requires separate [maintenance provisioning](../../Code/Roleplay/Modules/Property/Server/PropertyProvisioning.Server.cs). Without independent evidence of the expected journal sequence and digest, leave it unavailable. An empty journal also requires explicit proof of a first installation. Never infer that from an empty directory. A replay or append invalidates earlier continuity evidence. The [recovery assessment](../../Code/Roleplay/Core/Server/PropertyRecoveryBoundary.Server.cs) needs matching intent, title and funds histories from one paused writer. Missing funds evidence leaves recovery unavailable. Neither settings example supplies this evidence or enables settlement.

## Dedicated restore prerequisites

These are maintenance checks for a paused dedicated installation. The comparisons are internal. No operator command supplies a checkpoint or authorizes settlement.

1. Stop admissions and writes. Preserve the original data, including uncertain writes. Confirm the installation identity, mounted storage and exclusive writer before restoring a consistent backup of profiles, intents, titles and funds. Independently verify opening account positions and prior posting IDs.
2. Obtain the latest approved checkpoint for **each journal** from a separately protected source for that installation and recovery point. Verify origin, integrity and freshness. A matching old backup and old checkpoint can both be stale. Never generate expectations from the restored files, directory counts or replay results.
3. Recover all three histories. For each nonempty journal, compare its exact positive global row sequence and 32 raw bytes of the final canonical row's SHA256 digest, including its previous digest. The file wrapper has a different hash. Each [intent](../../Code/Roleplay/Modules/Economy/Server/PropertyIntents/PropertyIntentJournal.Server.cs) contributes one row. A hold followed by settlement contributes **two** [funds rows](../../Code/Roleplay/Modules/Economy/Server/PropertyIntents/PropertyFundsJournal.Server.cs) for one transaction. See [title continuity](../Property/Continuity.md) for the separate title sequence.
4. For a genuinely empty history, require independent approval of a first installation for that journal, sequence zero and an explicit empty byte array. A missing directory or absent checkpoint cannot establish an empty history. Retire first-install approval once initialized.
5. Keep recovery closed on any missing or inconsistent evidence. Investigate divergent rows, lost tails and unconfirmed writes without truncating history or replacing the expected checkpoint to force a match. Compare only idle recovered journals. Repeat comparison after any append or replay, even a replay of identical bytes.

### Verify all three histories together

Keep the installation paused while comparing the same restore point across all three journals. Each journal has its own sequence. For example, provisioning a vacant title, recording one intent, recording a hold, assigning the title and settling the hold yields one intent row, two title rows and two funds rows in an otherwise empty fixture. The funds history still represents one transaction.

The internal [continuity set](../../Code/Roleplay/Modules/Property/Server/PropertyContinuitySet.Server.cs) requires all three current matches against the exact journal instances used for recovery. Missing evidence or a busy writer prevents verification. If any writer is replaced, replayed or advances, discard the previous set and repeat verification against the live writers. Even a byte-identical replacement needs a new match.

The set cannot establish that the external checkpoints came from one installation and recovery point. Verify that provenance separately. A valid set can still describe a pending hold or an acquired title awaiting settlement. Keep affected accounts and titles blocked until reconciliation confirms a safe outcome.

A match verifies one in-memory publication. It cannot detect subsequent disk changes without replay. Before reopening, the coordinator must confirm all three matches are still current together, reconcile receipts and account positions, and enforce unresolved account and property blocks. Dedicated restore and interruption trials remain required.

### Triage after an interrupted purchase

Stop admissions and preserve the matched backup before interpreting the [reconciliation results](../../Code/Roleplay/Modules/Economy/Server/PropertyIntents/PropertyIntentReconciliation.Server.cs). These are internal offline checks. No console command completes a purchase.

A [quote](../../Code/Roleplay/Core/Server/GameManager.PropertyQuotes.Server.cs) expires at 30 seconds. Temporary vacancy claims end with their session. **A recorded intent has no expiry time.** An old quote, a disconnect or a server restart cannot cancel it. If someone reports an expired purchase, locate the transaction in all three verified histories before considering a new request.

Match the transaction ID, buyer, map, group, vacant revision and agreed price in `drn_property/intents`. Match the acquisition in `drn_property/titles` by transaction and title identity. A grant, current owner or current listing cannot prove the original purchase price. Match each phase in `drn_property/funds` to those terms. Check its distinct posting ID, before and after positions, title evidence and cancellation flag.

| Recovered evidence | Administrative action |
| --- | --- |
| Expired quote only, no durable effects | Discard the quote. After independent checks exclude missing history or a debit, require a fresh observation and consent for any future attempt. |
| `PendingHold` — intent alone | Keep the buyer and group blocked. Investigate whether a funds write started. For the first transaction use the independent checks below. |
| `PendingTitle` — intent and held funds | Preserve the reservation across restart. Verify the original vacancy and investigate any uncertain title write. Keep both blocks. Do not charge the profile or start a second purchase. |
| `PendingSettlement` — intent, hold and acquisition | Keep access closed even if the buyer appears as owner. Confirm the historical acquisition, original hold and independently approved settlement posting with the recovery owner. Obtain a new checkpoint after any settlement. |
| `Settled` — intent, acquisition and settled funds | Verify the separate profile debit and complete manifest below before restoring access. A funds row alone cannot confirm profile payment. |
| `Cancelled` — final cancellation without acquisition | Confirm no profile debit and no outstanding reservation for that transaction. Preserve the final cancellation. Never reopen that transaction. |
| Orphan, conflicting identities, unavailable history or missing expected evidence | Stop restoration. Reconcile against an independently verified matched backup. A truncated file or incomplete grant invalidates replay. Never remove a row to make the remainder load. |

The [restore checks](../../Code/Roleplay/Core/Server/PropertyRecoveryLocks.Server.cs) rebuild pending account blocks and restrict unresolved groups. Orphans and multiple pending transactions for one buyer prevent a successful restore. Keep admission closed if any required block cannot be restored.

### Before cancelling a pending transaction

Keep the installation writer paused and the affected buyer and group blocked. The [funds model](../../Code/Roleplay/Modules/Economy/Server/PropertyIntents/PropertyIntentFunds.Server.cs) recognizes cancellation before or after a hold. The staged recovery path accepts only `PendingTitle` with an actual hold. Leave `PendingHold` blocked for independent investigation. Match the transaction, buyer, property, vacant revision and price against the verified intent. Check the funds history independently. After acquisition, investigate settlement instead.

The internal [title check](../../Code/Roleplay/Modules/Property/Server/PropertyAcquisition.Server.cs) requires an idle recovered writer, the exact vacant revision, no acquisition for that transaction and no pending claim on the group or by the buyer anywhere. A vacant title cannot identify the intended buyer. A successful check reserves nothing. Replay clears temporary claims, so an empty claim list after restart cannot prove cancellation is safe.

Require independent, durable confirmation that no delayed or retried acquisition can commit for that transaction. Maintain exclusive control through the final decision and repeat the checks if any evidence changes. Without that guarantee, leave the blocks in place. A verified final cancellation releases any existing reservation without crediting the posted balance or debiting the profile. There is no operator cancellation command.

#### Coordinator cancellation evidence

Under one exclusive installation lease, call [PropertyContinuitySet.VerifyCancellation](../../Code/Roleplay/Modules/Property/Server/PropertyCancellation.Server.cs) with the current intent, title and funds journals, a `CancellationApproval`, the active lease ID and an independent verifier. Supply the original terms, verified pre-debit profile position, current funds position, unique cancellation posting ID and lease ID. A held payment advances the funds sequence separately. Never substitute the hold receipt for the cancellation posting.

The verifier must authenticate the latest approval against a separate durable registry, exclude superseded decisions, verify the profile position and absence of a debit, and confirm that the posting is reserved exclusively across all histories. Return `CancellationVerification` for that exact approval with `AcquisitionRetired`, `PostingExclusive` and `LeaseCurrent` confirmed, or return null on uncertainty. Never derive that answer from the local vacancy or echo unverified input.

The check writes nothing. Discard its result on any callback, lease change, replay or writer change. Keep the acquisition exclusion effective across restart. If the registry retired an intent before a cancellation row became durable, the restored local history can still show a pending purchase. Keep admissions closed until that independent record is reconciled. The internal purchase and restore paths do not consult the registry automatically.

#### Cold cancellation runbook

**Keep admission closed.** These are offline coordinator checks for a paused installation. No live operator workflow supplies authenticated retirement or enforces the exclusive lease. The [staged cancellation path](../../Code/Roleplay/Core/Server/PropertySettlementRecovery.Server.cs) cannot establish either condition on its own.

1. Preserve the original files and pause all writers, sessions and new claims. Identify the installation and backup epoch independently. Replay intents, titles and funds from the same approved backup, using independently verified funds openings and prior posting identities. Compare each sequence and canonical tip. Recover the complete profile roster and transfers from the matching backup.
2. On the same profile writer with no attached players, call `TryRestoreInstallation` with the current continuity set, exact roster positions and every approved settled debit. Supply an explicit empty debit list if none exist. Require successful verification, a restored transaction block for the buyer, one matching `PendingTitle` and the unchanged vacant revision. A debit-only check cannot establish this baseline.
3. Before any terminal write, have the independent authority permanently retire acquisition for this transaction, reserve a distinct cancellation posting and attest to the latest exact approval under the current lease. Preserve retirement across restart, including after a failed write. A stale, revoked or missing proof cannot be reused. Do not mark an ordinary pending transaction permanently cancelled merely because it appears in the restore plan.
4. Under uninterrupted exclusion, `TryCancelHeld` checks the approval and attempts one final funds row. Keep the buyer and property blocked. For an opening of 500 and a hold of 350, the verified funds position advances from sequence 1 to 2. Posted funds stay at 500 and reserved funds fall from 350 to zero. The profile remains at its opening position and the title remains vacant.
5. Obtain a fresh independent checkpoint covering the terminal row, replay the funds history and compare all three histories again. Confirm the original terms, hold posting, distinct cancellation posting, unchanged balance, absent acquisition and final cancellation flag. Verify the complete profile roster and debit manifest again. The hold posting, cancellation posting and cancelled transaction ID must all remain unavailable as profile transaction or posting IDs.
6. With the original [recovery locks](../../Code/Roleplay/Core/Server/PropertyRecoveryLocks.Server.cs) still holding the buyer block, pass the exact cancelled transaction ID as `releaseCancelled` to `TryRestoreInstallation`. Verify release once. On a fully cold restart with new locks and no retained block, omit that argument and run the complete installation check. Discard continuity evidence from previous writer instances.

**Stop conditions.** If retirement is uncertain, history is incomplete, the roster or lease changes, an identity collides, a claim appears or a write loses acknowledgement, preserve all evidence and leave admission closed. Investigate the latest independent manifest before another attempt. If the history and durable retirement record cannot be reconciled, there is no safe local repair. Never erase the intent, invent a replacement posting or reverse the hold by editing a balance.

**Checkpoint lifetime.** Keep the exact continuity set, verified profile writer, buyer position and roster checkpoint from the successful installation check. A failed or replacement verification requires a fresh full check. The [title writer](../../Code/Roleplay/Modules/Property/Server/PropertyAcquisition.Server.cs) excludes new claims during the funds append and readback. After an append attempt, even a failure can leave a durable cancellation. Reconcile the recorded phase and independent retirement before deciding whether a retry is safe.

### Verify the profile debit before reopening

Use the [profile debit guide](../Economy/PropertyDebits.md) and [settlement recovery checks](../../Code/Roleplay/Core/Server/PropertySettlementRecovery.Server.cs) with the writer paused. Require the complete account roster, linked transfers and an independent manifest with exactly one approved debit per settled transaction. Match the buyer's pre-debit **profile** position (account, sequence, balance and prior receipt), transaction ID, agreed price and settlement posting ID. The hold has its own posting ID and advances a separate funds sequence.

For example, the [offline purchase fixture](../../ServerTests/Contracts/Inspection/PurchaseStart.cs) opens at 500 and purchases for 500. The hold advances funds to sequence 1 with 500 posted and 500 reserved. Settlement advances funds to sequence 2 with zero posted. The profile still needs exactly one debit from sequence 0 to 1, leaving zero and recording the settlement posting as its receipt.

After lost acknowledgement, retain the block and have the recovery owner check the exact request against verified storage. A missing debit requires independently approved offline reconciliation. Never create a replacement ID. Independent readback must return `Repeated` before releasing the block. Title access stays closed until the complete manifest verifies against fresh journal evidence. After restart repeat the comparison with the reopened journals.

### Crash before the first hold

**Keep admission closed.** One durable intent, a vacant title and zero funds rows can result from either a crash before the first hold or loss of that hold during restore. The [recovery assessment](../../Code/Roleplay/Core/Server/PropertyRecoveryBoundary.Server.cs) can report `PendingHold` in both cases. It flags the buyer and property for blocking. This classification cannot establish history completeness.

No standard [checkpoint policy](../../Code/Roleplay/Modules/Property/Server/PropertyContinuitySet.Server.cs) accepts this combination. `FirstInstall` requires three approved empty journals. `TitlesOnly` requires populated titles without acquisitions and two approved empty payment journals. `Existing` requires positive counts in all three. Preserve the original files and investigate independently. Never discard the intent, substitute a first-install approval, recreate a hold or retry a debit based on local absence.

The separate [typed pre-hold check](../../Code/Roleplay/Modules/Property/Server/PropertyPreHold.Server.cs) requires a trusted external verifier. It has no operator command or automatic recovery path.

1. Require a separately protected, authenticated backup manifest for the same installation, writer epoch and paused recovery point. It must explicitly identify the first transaction and record that no funds write has begun. Verify freshness against an independent monotonic record that survives restoration of the local backup.
2. Require exactly one intent with its canonical SHA256 tip, a positive title row count and tip, and an explicit funds entry with count zero and an empty byte array. Require an intact, verified empty funds backup and opening account records. A missing directory, omitted entry or unreadable source fails verification.
3. Match the exact buyer, transaction ID, agreed price, map, group and vacant revision. Require the current vacant title at that revision, zero historical acquisitions, and independently verified profile position with no corresponding debit. Require one unretired approval for the exact reserved hold posting ID, zero actual holds, zero reserved balance and no conflicting receipts.
4. Before the first funds write can start, the exclusive writer must durably retire that specific pre-hold approval in the independent record. If retirement, write ordering or acknowledgment is uncertain, keep recovery closed. A stale manifest must fail even if the restored files still match it.
5. Recheck the same three idle generations before using evidence. A failed verification permanently invalidates that evidence set. The assessment must retain the buyer and property blocks for explicit reconciliation. It grants no permission to move money, assign a title or reopen the account.

### Recover an unused hold posting after cancellation

A first cancellation without a hold leaves one final funds row. It records the cancellation posting. The original reserved hold ID exists only in independent evidence. Keep the installation closed if that evidence is unavailable, including after a lost write acknowledgement. Replay the exact terminal row against fresh checkpoints before attempting this comparison.

For a cold restore with new locks, use the [installation restore](../../Code/Roleplay/Core/Server/PropertySettlementRecovery.Server.cs) with the exact current continuity set, its profile writer, the complete current roster and all approved settlement debits. The internal call for one unheld cancellation is

```csharp
var evidence = new PropertyRecoveryLocks.UnusedHoldEvidence( original, lease, verify );
bool restored = locks.TryRestoreInstallation( continuity, writer, positions, approved, unusedHold: evidence );
```

Omit `unusedHold` when every cancellation has a recorded hold. The restore rejects extra evidence or more than one unheld cancellation. The optional `releaseCancelled` argument applies only to an exact retained block as described above.

- Supply the original `PreHoldApproval` with the first intent, historical buyer position, unused posting and original intent, title and empty funds checkpoints. The current installation checkpoints must cover all subsequent rows. For example, a buyer who opened at 500 and later received a credit of 1 has 500 in the original approval and 501 in the current roster.
- The verifier receives that approval and the recovered terminal posting ID. Authenticate the original manifest and historical checkpoint prefixes, exact cancellation, absence of a corresponding profile debit and permanent exclusion of the unused ID. Return `PropertyContinuitySet.UnusedHoldVerification(original, cancellationPosting, lease, 1, true, true)` only for one matching approval under the current nonempty lease. Return null on uncertainty.
- [TryVerifyUnusedHold](../../Code/Roleplay/Modules/Property/Server/PropertyUnusedHold.Server.cs) compares the historical cancellation against the supplied evidence. The roster check reserves the unused posting, cancelled transaction ID and cancellation posting against reuse in either profile role. Duplicate, unrelated or stale proof, a conflicting receipt or a changed journal prevents restore. Keep admission closed until a fresh complete verification succeeds.

## Recover title history

After a storage failure, preserve the history and correct the storage problem first. Run `rp_property_recover` on the dedicated host. This releases temporary vacancy holds and retries reading the title journal. Look for `Property title history recovered.` If recovery fails, stop access changes and investigate storage before retrying. Recheck any unconfirmed grant against the recovered title.

Successful replay cannot establish that every expected record was present. Verify storage continuity separately. This command cannot create a missing title, refresh bindings or reconcile payments. Keep title provisioning and transaction recovery separate from price changes.

## Built-in prices for the downtown map

For `thieves.rpdowntown3t` with no `darkrp/property-prices/thieves.rpdowntown3t.json`, the server uses these built-in prices for the seven building groups:

| Group | Doors | Price |
|---|---|---|
| `downtown.bldg_001` | 1 | 4,000 |
| `downtown.bldg_013` | 2 | 6,500 |
| `downtown.bldg_033` | 3 | 6,500 |
| `downtown.bldg_054` | 3 | 6,500 |
| `downtown.bldg_021` | 5, two floors | 9,000 |
| `downtown.bldg_p410` | warehouse pair | 12,000 |
| `downtown.bldg_p373` | garage pair | 12,000 |

The [fitted door trade catalog](../Downtown/Door-Trades.md) adds one property group per unit, named `downtown.trade_*`, to the built-in list: 1,500 for one door plus 750 per further door (at most 9,000), 1,500 per garage bay, and 6,500 for the shop fronts. A price file for this map replaces **all** built-in prices, including the new door groups, so list every group you still want for sale. `{ }` makes nothing purchasable. A `downtown.trade_*` ID that no longer exists (doors are sometimes regrouped) is skipped with a server-log warning, so the rest of the file still applies; update or remove that entry. A unit keeps the ID of its first door, so check the prices of units that gained doors. Any other unknown group ID rejects the whole file.
