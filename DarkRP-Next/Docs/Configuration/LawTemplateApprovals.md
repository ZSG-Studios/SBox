# Host review of law templates

The host can approve an exact template ID and wording for later consideration. Approval grants no player or council privileges and activates no law. See [city laws](../Laws.md) for the host commands and player view.

## Review and revoke

1. Review the [mounted suggestions](../Addons/LawTemplates.md) on the host. Keep the approval file private at `darkrp/law-template-approvals.json` in server `FileSystem.Data`.
2. Start with the [empty JSON object](law-template-approvals.empty.json) (`{}`). A blank file is invalid. The [Reedport example](law-template-approvals.example.json) approves only the arcade wording in the [city charter pack](../../Examples/Addons/Reedport). The ferry entry remains unapproved.
3. Check the file against the [schema](law-template-approvals.schema.json). Each exact `pack.template` key takes a single `SuggestedText` field. Use 1–512 UTF-16 units of NFC plain text on one line, with single interior spaces only. No angle brackets, control or format characters. Duplicate keys, unknown fields and changed punctuation fail the loader. Schema checks alone cannot verify membership, exact wording or UTF-16 length.
4. Remove a review to revoke it or use `{}` to revoke all. Each host enactment creates a fresh review store. A missing file approves nothing. Revocation leaves existing laws in place.

## Compare reviews offline

Run [Compare-LawTemplateApprovals.ps1](Compare-LawTemplateApprovals.ps1) from the project root in PowerShell 7 with the [private reader helper](README.md#offline-script-dependencies). Supply two complete review files and all proposed local `.drnlaw` paths. Use `@()` for no suggestions. The script reads the supplied files without printing the wording or contacting a host.

```powershell
$d = './Docs/Configuration'
$compare = "$d/Compare-LawTemplateApprovals.ps1"
$pack = './Examples/Addons/Reedport/Assets/reedport/charter'
$arcade = "$pack/arcade.drnlaw"
$ferry = "$pack/ferry.drnlaw"
$review = "$d/law-template-approvals.example.json"
$empty = "$d/law-template-approvals.empty.json"
& $compare -Before $empty -Candidate $review -Suggestions $arcade,$ferry
& $compare -Before $review -Candidate $review -Suggestions $ferry
& $compare -Before $review -Candidate $empty -Suggestions $arcade,$ferry
```

1. The arcade review is an `ExactMatch` at 90 UTF-16 units. The ferry is `Unreviewed`. Both rows show `CandidateValid = True`.
2. With just the ferry supplied, the arcade row shows `MissingSuggestion`. Both rows show `CandidateValid = False` even though `ReviewChanged` is false. This flag compares the two review files only.
3. With an empty candidate, the arcade review is `Withdrawn`. Withdrawing a review does not repeal an existing law.

Changing case or punctuation in one suggestion produces `TextMismatch`. A single mismatch or missing reviewed ID invalidates the entire candidate, including other exact matches. Restore matching suggestions, remove stale reviews or review the revised wording before replacing it. Duplicate IDs, invalid text and unexpected fields stop comparison before any rows. Local suggestions must contain exactly `TemplateId` and `SuggestedText`. Empty reviews with no suggestions or previous entries produce no rows.

`ReviewedUnits` measures the candidate wording after JSON decoding. `ExceedsDefaultLimit` compares it with the default 256-unit enactment limit. Both fields are blank for omitted reviews. An exact 257–512 unit review can pass with this warning. The script cannot confirm mounts, the configured `MaxTextLength`, module status, capacity, cooldown or authority. It never enacts a law. **Do not use `rp_law_enact` as a preview.**

## Apply the review

Enable Law and Characters. The dedicated host command `rp_law_enact reedport.arcade` immediately enacts the law if accepted. It also starts the scene-wide cooldown. Each attempt checks [law limits](LawPolicy.md), current template discovery and exact wording. A missing reviewed template or any wording mismatch rejects the whole review. Fix the file or mount and retry. The approval file accepts up to 512 UTF-16 units, but the default enactment limit is 256. A valid review can exceed the current policy limit.

[Advisory poll approvals](README.md#civic-proposal-approvals) in `darkrp/proposal-approvals.json` cannot authorize a law. A poll result never enacts the template. To verify a successful enactment, use the page number in the announcement and [read the active law](LawPolicy.md#read-active-laws). Only the dedicated host can repeal with `rp_law_repeal reedport.arcade`. Repeal requires Law and works with Characters disabled.

## QA reproduction

Try the example with both Reedport entries. Only the arcade pair should qualify. Change one punctuation mark in the review and attempt enactment. Expect denial. Restore the exact text and enact, then remove the pack. The active law must remain readable and repealable. Repeal the arcade law, remount the pack and wait for the cooldown to expire. With `{}` in the approvals file, expect denial. Restore the exact review and retry to confirm acceptance.
