# Salary policy for server owners

**No salaries are configured by default.** Ready players can enter `rp_salary` for a private preview of their current job’s gross amount, tax, net and interval. Characters, Jobs and Economy must be enabled. The preview shows the [tax rate](SalaryTax.md) calculation without changing balances. Delivery rewards remain separate.

**Automatic payroll is disconnected.** The host validates and stores `PayAutomatically`, but the game loop does not call the payroll routine. Offline tests invoke it directly. Even with `true`, the current server schedules no credits. Reserve the [opt-in example](salaries.opt-in.json) for isolated tests. Omit the flag or set it to `false` to keep previews only if a future build connects payroll.

## Prepare the file

Use `darkrp/salaries.json` under server `FileSystem.Data`. Choose the [built-in example](salaries.example.json), [Harbor example](salaries.harbor.json) or [empty reset](salaries.empty.json). Check edits against the [schema](salaries.schema.json).

| Field | Default | Rule |
| --- | --- | --- |
| IntervalSeconds | 300 | One shared interval of 60–86,400 seconds |
| PayAutomatically | `false` | Use only JSON `true` or `false`. Quoted values, numbers and null reject the file. |
| Amounts | `{}` | Map exact active job IDs to 1–1,000,000 whole currency units per interval |

All fields are optional. Each successful reload replaces all prior rules. Omitting `PayAutomatically` resets it to `false` even after a previous opt-in. Omit a job to remove its salary. Zero, fractions, exponent notation, quoted numbers, duplicate keys and extra fields fail validation. Use lowercase `pack.job` IDs, with each part matching `[a-z][a-z0-9_]{0,31}`. Schema validation alone cannot verify active jobs, duplicate keys or integer spelling.

The built-in example quotes $25 gross for `drn.citizen` and $40 gross for `drn.courier` per 300 seconds (5 minutes). The Harbor example requires the [approved addon job](README.md#optional-addon-job-approvals) `harbor.dock_clerk`. It quotes $50 gross for the clerk and $25 gross for the citizen per 600 seconds (10 minutes). The courier has no quote in that file. Listing a job grants no job access.

## Preview one interval offline

From the project root in PowerShell 7, run [Preview-Salary.ps1](Preview-Salary.ps1) with two explicit local policy copies and an exact job ID. Use the [empty salary file](salaries.empty.json) for no amounts or the [empty tax file](salary-tax.empty.json) for zero tax. A missing path is an error.

```powershell
$d = './Docs/Configuration'
$preview = "$d/Preview-Salary.ps1"
$rateFile = "$d/salary-tax.example.json"
& $preview -Salaries "$d/salaries.example.json" -Tax $rateFile -JobId drn.citizen
& $preview -Salaries "$d/salaries.harbor.json" -Tax $rateFile -JobId harbor.dock_clerk
& $preview -Salaries "$d/salaries.harbor.json" -Tax $rateFile -JobId drn.courier
```

| Job and policy | Interval in seconds | Gross | Tax | Net |
| --- | ---: | ---: | ---: | ---: |
| Citizen, built-in | 300 | 25 | 3 | 22 |
| Dock Clerk, Harbor | 600 | 50 | 6 | 44 |
| Courier, Harbor | 600 | — | — | — |

`HasAmount = False` leaves all three currency fields blank. A configured salary taxed at 10,000 basis points instead shows `HasAmount = True` and net 0. The [integer calculation](SalaryTax.md#calculation) drops the fractional part of tax once. For example, gross 7 at 1,250 basis points gives tax 0 and net 7.

The script checks both files before returning a row. Without `-ActiveJobIds` it assumes every listed ID is active and returns the original columns. It reads no host data, changes no balances and schedules nothing, regardless of `PayAutomatically`.

### Check a proposed active job list

Pass the complete set of active built-in and approved addon IDs you expect after the change. Use exact lowercase IDs with no duplicates. This is your own snapshot. The script cannot discover jobs or confirm module switches, player readiness or the last accepted pair.

```powershell
$d = './Docs/Configuration'
$preview = "$d/Preview-Salary.ps1"
$active = @('drn.citizen','drn.courier','harbor.dock_clerk')
& $preview -Salaries "$d/salaries.harbor.json" -Tax "$d/salary-tax.example.json" -JobId drn.courier -ActiveJobIds $active
& $preview -Salaries "$d/salaries.empty.json" -Tax "$d/salary-tax.empty.json" -JobId drn.citizen -ActiveJobIds @()
```

- The first row shows `JobActive = True` and `HasAmount = False`. Courier is in the supplied set but has no Harbor salary.
- The second row shows both flags false. An explicit `@()` means no active jobs. The empty salary reset is valid with that set. A requested ID outside the set has no quote.
- Remove `harbor.dock_clerk` from the first list and request `drn.citizen`. The clerk still has a configured amount, so the entire pair fails without a row. Restore the ID if it is active or remove its stale salary entry. Tax has no job IDs, but an invalid tax file still blocks the preview even with empty salaries.

A null list, duplicate IDs and malformed IDs fail even with the empty salary reset. To skip this check entirely, omit `-ActiveJobIds`.

## Load and recover

After changing jobs or approvals, run `rp_jobs_refresh` first. Edit both files before running `rp_salaries_reload` on the active dedicated host. Check for `Salary and tax preview rates loaded.` The first eligible `rp_salary` request with an available job catalog also loads the pair if the host has not attempted it yet.

The host publishes both files together. Initially, a missing salary file means no quotes and a missing tax file means zero tax. An invalid first load makes previews unavailable. Fix the files and explicitly reload. After success, a failed read, invalid entry or removal of either previously loaded file retains **both** previous values. The current job must still be active. Remove obsolete entries after pack changes.

A rejected reload also retains the previous opt-in value. To turn it off while keeping rates, remove the field or set it to `false` and reload both files successfully. To clear salary amounts, turn off automatic pay and restore the 300-second interval, write `{}` to `darkrp/salaries.json`. To restore zero tax, write `{}` to `darkrp/salary-tax.json`. Keep both files valid and run `rp_salaries_reload`. Neither `rp_settings_reload` nor `rp_jobs_refresh` applies the pair.

## Check a player preview

Load the built-in salary example and the [12.5% tax example](salary-tax.example.json) together. As a ready Citizen, run `rp_salary` without arguments in the player console and check private replies (**P**). Expect this reply.

```text
Preview only: drn.citizen — $25 gross, $3 tax, $22 net every 300s. This preview does not issue a payment.
```

The interval describes one quote. You can request another preview after the normal 0.25-second request throttle. With an empty salary policy, expect `No salary configured for drn.citizen.` A failed first load with a valid current job instead gives `Salary previews unavailable.`

## Troubleshoot a rejected pair

Use the dedicated host log to identify the failed step. The loaders name the DATA file and omit rejected job IDs, file contents and system exception details.

| Warning fragment | Operator action |
| --- | --- |
| `Cannot check` | Verify the server can access the DATA directory. A failed existence check cannot establish that an optional file is absent. |
| `Cannot read` | Check read access to the named file and confirm it is available to the server. |
| `Invalid darkrp/salaries.json` | Check exact key spelling, duplicate keys, integer bounds and the boolean flag. Verify each job against the refreshed catalog. |
| `Invalid darkrp/salary-tax.json` | Use only `RateBasisPoints` with a whole number from 0 to 10,000, or `{}` for zero tax. |
| `Salary or tax file removed` | Restore the previously loaded file or supply its explicit reset. Check both files if the message does not name one. |
| `Salary preview unavailable` | Check Characters and Jobs and run `rp_jobs_refresh` before retrying the pair. Economy must also be enabled for player previews. |

For preview-only operation, confirm `PayAutomatically` is absent or `false` in the salary file. Correct both files, run `rp_salaries_reload` and wait for the success log. An unchanged preview cannot prove a flag change took effect. Even a tax error can prevent an intended opt-out.

## QA reproduction

1. Supply both built-ins and the Harbor clerk. Load the Harbor file and check both quotes, the interval and the unlisted courier.
2. Remove the clerk from the active set. The same file must fail reload. The clerk lookup now fails while the citizen quote remains 25. Try an invalid file changing the citizen amount alongside a stale ID and confirm no partial update.
3. Load the built-in example, then the empty file. Confirm all quotes disappear and no files or balances change during lookup or reload.
4. In an isolated policy fixture, load the opt-in example with valid tax settings. Inspect the stored flag for `true`. The player preview is identical to the built-in example with the same tax. Change the flag to `null` or repeat its key and expect rejection with the prior policy intact. Reload the original built-in example and verify the flag returns to `false`.
