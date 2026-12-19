# Host review of job agendas

The optional file `darkrp/job-agenda-approvals.json` belongs in dedicated server `FileSystem.Data`. A fresh store approves no instructions. Run `rp_agendas_reload` on the dedicated host to apply reviews. Ready players use [`rp_agenda`](../JobAgenda.md) for a private reply about their current job. Neither `rp_jobs_refresh` nor `rp_settings_reload` applies it. Reviewing a brief grants no job, permission or salary.

## Check the baseline

The [first-install setup](FirstInstall.md#check-the-city-guide-and-language) leaves both `Modules.Characters` and `Modules.Jobs` enabled by default. Agenda discovery requires both and a current job catalog. There is no separate agenda switch.

For a ready player with a current job, `No approved agenda for your current job.` means discovery succeeded but no matching reviewed brief was available. If the player sees `Job agendas unavailable.`, check discovery before editing the review file.

## Review Harbor

1. Mount Harbor and its separate [HarborAgenda companion](../Addons/JobAgendas.md). Verify the sources independently. Review the [job approval example](job-approvals.example.json) for `darkrp/job-approvals.json`. It allows two occupants for `harbor.dock_clerk`. Follow the [job approval steps](README.md#optional-addon-job-approvals) to admit the job.
2. Compare the [approval example](job-agenda-approvals.example.json) with the [dock clerk brief](../../Examples/Addons/HarborAgenda/Assets/harboragenda/briefs/dock_clerk.drnbrief). Use the exact canonical job ID as the key. Copy the exact `Instructions` from the mounted brief. Add an optional operator translation as `FrenchInstructions` in the review only, as in the [bilingual example](job-agenda-approvals.bilingual.example.json). Save the review in `darkrp/job-agenda-approvals.json`. Punctuation, spaces and capitalization must match. French requests fall back to the original when the translation is omitted. A translation cannot approve a changed source.
3. Validate the file against the [schema](job-agenda-approvals.schema.json). Each ID has two dot-separated parts matching `[a-z][a-z0-9_]{0,31}`. Each text must be one NFC plain line of 1–240 UTF-16 units. Use single interior spaces. No markup, angle brackets, controls or malformed Unicode. The host enforces UTF-16 length, normalization and spacing beyond the schema checks. The host also checks duplicate keys, active discovery and exact wording.
4. Run `rp_jobs_refresh` after job or admission changes, then `rp_agendas_reload`. Check for `Job agenda approvals loaded.` A ready clerk can enter `rp_agenda` without a job ID. Check private replies (P) for `Agenda (harbor.dock_clerk):` followed by the exact reviewed text. The host checks the current job and mounted wording on every request. The underlying pack text is public.
5. Remove one review or use the [empty allowlist](job-agenda-approvals.empty.json) to revoke all. Reload and confirm success. If retiring a job, remove any orphaned brief before refreshing. Failed discovery blocks even an empty reload.

## Compare local reviews before reloading

Run [Compare-JobAgendaApprovals.ps1](Compare-JobAgendaApprovals.ps1) from the project root in PowerShell 7. Supply private copies of the previous and candidate review files and all proposed local `.drnbrief` paths as an array. Use `@()` for no briefs. The script only reads files and reports IDs and outcomes without printing the instructions.

```powershell
$d = './Docs/Configuration'
$brief = './Examples/Addons/HarborAgenda/Assets/harboragenda/briefs/dock_clerk.drnbrief'
$review = "$d/job-agenda-approvals.example.json"
$empty = "$d/job-agenda-approvals.empty.json"
$compare = "$d/Compare-JobAgendaApprovals.ps1"
& $compare -Before $empty -Candidate $review -Briefs $brief
& $compare -Before $review -Candidate $review -Briefs @()
& $compare -Before $review -Candidate $empty -Briefs $brief
```

Expect `ExactMatch`, `MissingBrief` and `Withdrawn` in order. Check every row even if `ReviewChanged` is false. That flag includes translation changes. Only the source `Instructions` is compared to the local brief. `BriefPresent` describes the supplied local files.

| Result | What it means |
| --- | --- |
| `ExactMatch` | Candidate and brief match after JSON decoding. Equivalent JSON escapes are fine. |
| `TextMismatch` | Even changing `Start` to `start` or adding a punctuation mark blocks reload. Recheck the entire wording before updating a review. |
| `MissingBrief` | The candidate still reviews an ID absent from the supplied briefs. Restore its brief or withdraw the review. |
| `Withdrawn` | Only the previous file reviews the ID. A successful reload revokes that review even if the brief remains. |
| `Unreviewed` | A supplied brief has no review in either file. It remains unapproved. |

One `BlocksReload = True` row rejects the whole candidate for that discovery set. Duplicate job keys, repeated review fields, duplicate briefs for one ID or malformed inputs stop the comparison before any rows. The script expects exactly `JobId` and `Instructions` in each local brief. It cannot check mounts, active jobs, module switches or the host’s retained reviews. Verify discovery separately even when no rows block reload.

## Loading and recovery

The first eligible request with successful discovery attempts to load the file unless the host already attempted a load. An absent or invalid first file approves nothing. After correcting the file, run `rp_agendas_reload` explicitly.

Deletion after a successful file load, read failure or an invalid review retains prior approvals. A changed brief cannot use old wording. Missing or duplicate job references make discovery unavailable. Removing only the companion leaves membership unchanged. Restoring the original text can match a retained review again.

| Warning | Recovery |
| --- | --- |
| `Job agenda discovery unavailable` or `Check discovered job agendas` | Confirm Characters and Jobs are enabled and the job catalog was refreshed. Check all mounted briefs for missing jobs, duplicate references or invalid text. A disabled or unlisted addon job cannot support a mounted brief. |
| `Cannot read` or `Missing` | Verify DATA access and restore the file. Use `{}` for an intentional reset. Deletion still fails after a successful empty file load. |
| `Invalid` | Compare the original JSON against the mounted instructions. Use one review per active job and exactly one `Instructions` field. Check duplicate keys and punctuation locally. |

For recovery, restore the jobs and their approval file, run `rp_jobs_refresh`, then restore the matching briefs and reviews and run `rp_agendas_reload`. For retirement, revoke the review while the job and brief still match. Confirm success, remove the brief, then disable or unlist the job and refresh jobs. Check the remaining agenda set with `rp_agendas_reload`.

## QA reproduction

Start with the clerk approved and the agenda file absent. Expect no approved wording. Load the Harbor agenda example, then remove the loaded file and reload. Expect a missing-file warning and only the previously reviewed clerk pair to pass. Restore the file. Change one punctuation mark in the mounted brief. Expect reload failure and denial of the changed text. Repeat after removing the clerk or supplying duplicate entries. Restore both packs and the approved wording, then load `{}` and confirm denial even with the original brief.
