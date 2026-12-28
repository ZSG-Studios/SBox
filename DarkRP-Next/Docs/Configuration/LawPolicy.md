# Server law policy

Copy the [default example](law-policy.example.json) or [small council example](law-policy.small.json) to optional server file `darkrp/law-policy.json` in `FileSystem.Data`. The dedicated host reads it on each enactment attempt. See [city laws](../Laws.md) and [template approvals](LawTemplateApprovals.md).

| Field | Default | Accepted values | Meaning |
| --- | ---: | ---: | --- |
| AnnounceEnactment | true | true or false | Broadcast a notice after successful enactment |
| MaxActiveLaws | 12 | 1–64 | Maximum simultaneous active laws |
| MaxTextLength | 256 | 1–512 | Maximum UTF-16 code units in one law |
| ProposalCooldownSeconds | 60 | 1–86,400 | Minimum seconds between successful enactments in this scene |

Check the file against the [schema](law-policy.schema.json). Use exact field names, a JSON boolean for `AnnounceEnactment` and plain integer literals for limits. The loader also rejects duplicate fields and decimal or exponent notation that schema tools may accept. Each load starts from defaults for all omitted fields.

Law text must be a nonempty NFC-normalized line with no angle brackets, controls, format characters or malformed UTF-16. Ordinary spaces are allowed only inside the line. Supplementary characters count as two units. The validator preserves wording and rejects overlong text without truncation.

## Enact and repeal

Law and Characters are [enabled by default](settings.example.json). Both must be enabled for enactment and player reads. Disabling Law hides active laws and blocks enactment and repeal. Re-enabling it in the same scene restores access to the existing list.

`ProposalCooldownSeconds` measures the time since the last successful law enactment across all templates in this scene. The first enactment has no prior wait. Failed attempts and repeals leave the clock unchanged. The [civic proposal approvals](README.md#civic-proposal-approvals) used by `rp_poll_open` govern advisory polls separately. Voting can be disabled while laws remain available.

The host checks the policy, current discovery, exact approval, text, available space and cooldown. Duplicate active IDs or wording fail.

Set `"AnnounceEnactment": false` alongside your limits to suppress the enactment notice. The law still appears in private reads and starts the usual cooldown. Repeal still broadcasts a notice.

An absent initial policy uses defaults. Invalid input, a read error or deletion after a successful file load stops enactment even if prior limits remain in memory. Correct the file and retry. Use `{}` in the policy file to restore defaults. In the separate approvals file, `{}` blocks all new enactments.

Lowering a limit, revoking approval or unloading a pack leaves active wording intact. With Law enabled, the dedicated host can run `rp_law_repeal reedport.arcade` even with Characters disabled or the source pack removed. Repeal uses the active ID and does not reread either file. Repeal shifts page numbers and leaves the cooldown intact. Laws end on repeal or scene end and impose no automatic sanctions.

## Quiet enactment in a small city

1. Start with no active laws in the scene. Mount [Reedport](../../Examples/Addons/Reedport) and use [the small council policy](law-policy.small.json) for `darkrp/law-policy.json`. It sets `AnnounceEnactment` to false, allows five laws of up to 120 UTF-16 units each and sets a 300-second cooldown. The [default policy](law-policy.example.json) still announces enactments.
2. Review the [arcade approval](law-template-approvals.example.json) for `darkrp/law-template-approvals.json`. It approves only `reedport.arcade`. Run `rp_law_enact reedport.arcade` on the dedicated host. Success produces no public notice.
3. As a connected player with a ready profile, enter `rp_law_index`. Look for `1. reedport.arcade` in the private reply. Each index page lists up to four active IDs in enactment order. With five laws, use `rp_law_index 2` for the fifth.
4. Wait at least 0.25 seconds, then enter `rp_law reedport.arcade` to read the enacted wording privately. The index, exact ID and numbered reads share that cooldown. The number beside an ID is its current `rp_laws` page.

### Remove a template or repeal the law

To see how page numbers change, first review [the ferry wording](../../Examples/Addons/Reedport/Assets/reedport/charter/ferry.drnlaw). If approved, add `reedport.ferry` with its exact `SuggestedText` to the [approval file](LawTemplateApprovals.md#review-and-revoke), keeping the arcade entry. At least 300 seconds after enacting the arcade law, run `rp_law_enact reedport.ferry` on the host. The first index page now lists arcade as 1 and ferry as 2.

- **Remove the arcade template or its approval.** In the same scene, both laws stay in the index and `rp_law reedport.arcade` still returns the enacted wording. A review left behind for a missing or changed template blocks the whole approval file on the next enactment. Remove that review or restore the exact reviewed template before trying again.
- **Repeal the arcade law.** Run `rp_law_repeal reedport.arcade` on the host. Repeal broadcasts even under the quiet policy. Refresh `rp_law_index` to see ferry at 1. Now `rp_laws 1` reads ferry, `rp_law reedport.ferry` still reads ferry and `rp_law reedport.arcade` returns `Law is not active.` The approval file alone cannot bring the law back.

## Read active laws

A connected player with a ready profile can enter `rp_laws` or `rp_laws 1` to read the first law. Each page contains one law in enactment order. Allow at least 0.25 seconds between requests.

In `rp_help`, open **Voting**, select a page with **PgUp** or **PgDn**, then press **B** to read it. The guide lets you select pages 1–64. The private reader shows the actual page count and template ID. If the list changes, restart at page 1 because repeal moves later laws forward.

Check private replies (**P**) for `No active laws.` when the list is empty. With two active laws, requesting page 3 returns `Use rp_laws 1 through 2.` If no reply arrives, check the connection, profile, module switches and request timing.

## QA reproduction

1. Start with `{"Council":true}`. Expect rejection. The initial defaults remain in memory but the failed attempt cannot enact a law. Load the small example and verify false, 5, 120 and 300.
2. Check counts 4 and 5, lengths 120 and 121, and elapsed seconds 299 and 300. Only count 4, length 120 and time 300 pass. Reject negative counts, nonfinite time, multiline text and unpaired surrogates.
3. Load `{"MaxActiveLaws":1,"MaxTextLength":513}`. Expect failure with all four small-example values unchanged. Repeat with a duplicate key, wrong case, quoted number, read error and deleted file.
4. Load `{"MaxActiveLaws":1}`. Expect announcements enabled and limits of 1, 256 and 60. Load `{}` and confirm the full defaults. No step should grant permission or change any active law.
