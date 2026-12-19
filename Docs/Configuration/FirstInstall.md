# First install on a dedicated server

Use this checklist for a new city with built-in jobs, no staff assignments and no optional listings. It assumes a dedicated DarkRP Next host and a chosen launch map. Server destinations are relative to `FileSystem.Data`. Offline examples use paths from the project root. Keep backups and account information private.

## Rehearse a fresh city offline

From the project root in PowerShell 7, run [Preview-FirstInstall.ps1](Preview-FirstInstall.ps1) with the shipped files in place.

```powershell
& ./Docs/Configuration/Preview-FirstInstall.ps1
```

The [empty operator sample](first-install.empty.json) inherits [shipped defaults](settings.example.json). The script uses [Compare-Settings](Presets/README.md#compare-private-copies-offline) and the [job setup check](README.md#check-a-complete-job-setup-offline) with no definitions, briefs or overrides for built-in jobs. Keep the scripts, helper, schema and samples together. This rehearsal never discovers server DATA, writes settings or starts the game.

Expect all `Modules.*` switches to be true and both `ApprovedAddonJobs` and `SalaryAmounts` to be zero. The `drn.citizen` and `drn.courier` rows show the configured built-in policy. They remain `Mandatory` and `Enabled` in this rehearsal even if a module is off.

The final row, `JobSelectionModulesEnabled`, is true only when both `Modules.Jobs` and `Modules.Characters` are true after applying the map override. False means a module blocks `rp citizen` and `rp courier`. True confirms only those two switches. A player still needs a ready profile, a living spawned character and a permitted job change. This rehearsal does not verify staff assignments or report admission.

To rehearse the setup below, pass the operator file with `-Base`. Add `-Map` only to model a specific override. The paths are explicit and no map is detected.

```powershell
$d = './Docs/Configuration'
& "$d/Preview-FirstInstall.ps1" -Base "$d/Presets/small-city.json"
& "$d/Preview-FirstInstall.ps1" -Base "$d/Presets/small-city.json" -Map "$d/Maps/harbor.json"
```

| Inputs | MaxProps | DisconnectGraceSeconds | DeliveryPay |
| --- | ---: | ---: | ---: |
| Shipped defaults | 50 | 180 | 75 |
| Small city | 20 | 90 | 75 |
| Small city and Harbor | 20 | 150 | 110 |

`Origin` identifies the last layer supplying each setting. If validation fails, correct the named file and rerun. Omit `-Map` to model an absent override. Restore altered empty samples to `{}`. A failed rehearsal produces no report.

### Rehearse four Courier seats and a 15-second route minimum

Pass the [limited Courier preset](builtin-jobs.limited.json) separately from the city settings. The rehearsal reads it through the same [job setup check](README.md#check-a-complete-job-setup-offline).

```powershell
$d = './Docs/Configuration'
& "$d/Preview-FirstInstall.ps1" -Base "$d/Presets/small-city.json" -BuiltinJobs "$d/builtin-jobs.limited.json"
```

Expect `drn.courier` to remain `Enabled` with `CourierLimit` **4** and `DeliverySeconds` **15**. These two extra rows appear only with `-BuiltinJobs`. Substitute `"$d/first-install.empty.json"` to see the defaults of unlimited seats and 3 seconds. Neither setting changes `DeliveryPay`.

To check challenge timing, add `-CourierChallenge "$d/courier-challenge.example.json"` to the rehearsal above or to `Test-JobSetup.ps1`. The [shipped example](courier-challenge.example.json) is disabled. Use a private copy with `Enabled` set to `true` to test your proposed values. `CanFitDeliveries` checks only the minimum travel time. With the 15-second route preset, three deliveries need at least 45 seconds. A 45-second challenge fails because the last delivery must finish before the deadline. The sample’s 300 seconds leaves room for travel and starting routes. This check cannot predict route availability or player eligibility. The delay between challenge starts does not affect this calculation.

For an operator who chooses this preset, the destination is `darkrp/builtin-jobs.json`. On an existing dedicated host, use `rp_builtin_jobs_reload` from the host console after reviewing the [built-in job policy](BuiltinJobs.md). With five Couriers already seated, all five keep their jobs. At four occupied seats admission is still closed. At three, one new Courier can enter if the other job checks pass.

A route started under the 3-second default keeps that minimum after the reload. A new route requires at least 15 seconds and still requires reaching the destination. Reloading `{}` restores the defaults for future admissions and routes. An ongoing 15-second route keeps its minimum. Disabling Courier instead returns incumbents to Citizen and cancels their routes.

### Rehearse a rest benefit without food debits

The optional preset pairs [rest.json](Presets/rest-benefit/rest.json) with [needs.json](Presets/rest-benefit/needs.json). These are separate policies for `darkrp/rest.json` and `darkrp/needs.json`. Keep them out of main settings and map overrides.

```powershell
$d = './Docs/Configuration'
$p = "$d/Presets/rest-benefit"
& "$d/Preview-FirstInstall.ps1" -Rest "$p/rest.json" -Needs "$p/needs.json"
```

Expect `RestBenefitConfigured=True`, `RestBenefitSeconds=30` and `Needs.AllowV4FoodDebits=False`. The preset calls for 15 seconds of rest. Only a completed rest can pause future fullness drain. The pause adds no fullness and requires no food debit.

For the [Orchard example](rest.orchard.json), keep the same Needs file and substitute the Rest policy below.

```powershell
& "$d/Preview-FirstInstall.ps1" -Rest "$d/rest.orchard.json" -Needs "$p/needs.json"
```

Expect `RestBenefitCooldownSeconds=120`. If a completed rest earns the 30-second pause, the two-minute cooldown starts when that pause ends. An interrupted rest earns no benefit and starts no cooldown. A positive delay of 1–3,600 seconds requires `Enabled` true and positive `RestBenefitSeconds` in the [Rest policy](rest.schema.json). Zero or omission adds no delay. Neither example enables food debits.

Supply either file alone to see what is missing. Omitted files use fresh-install defaults. The final benefit row lists every blocking condition in `Origin`, including a zero duration even if both policies are enabled. Omit both options for the original report. This checks file settings only. It does not confirm a completed rest, a live player or successful [paired Needs and food approval loading](NeedsPolicy.md).

### Check when a map changes job selection

To try these examples, use the JSON objects as private copies of `-Base` and `-Map`. Omitted switches inherit their earlier values. Check the two module rows for the source of a disabled switch.

| Base file | Map file | JobSelectionModulesEnabled |
| --- | --- | --- |
| `{"Modules":{"Jobs":false}}` | `{}` | False |
| `{}` | `{"Modules":{"Characters":false}}` | False |
| `{"Modules":{"Jobs":false}}` | `{"Modules":{"Jobs":true}}` | True |
| `{"Modules":{"Characters":false}}` | `{"Modules":{"Jobs":true}}` | False |

## Review authored scene objects offline

From the project root in PowerShell 7, check the same local files with the [job spawn inspector](README.md#inspect-job-spawn-markers-offline) and [custody inspector](CustodyPolicy.md#inspect-serialized-scenes-offline). Keep both private helpers beside the scripts.

```powershell
$scenes = './Assets/scenes/minimal.scene','./Assets/scenes/system.scene'
foreach ($tool in 'Inspect-JobSpawnScene','Inspect-CustodyScene') {
    & "./Docs/Configuration/$tool.ps1" -Scene $scenes |
        Format-List @{Label='Inspector';Expression={$tool}}, Scene, EnabledLaunchRoots, Issues
}
```

Expect four separate reports. Both inspectors find one enabled launch root in `minimal.scene`. The file contains no serialized job spawn points, detention or release markers, or public fallback. Both report no enabled launch root in the companion `system.scene`. This is the expected inventory of the shipped files. The inspectors do not follow the loader’s map reference or combine scenes. Missing entries here do not establish what the mounted map contains. Verify the actual map and placement separately before relying on them.

### Review a replacement map offline

Before replacing a map, compare two private local `.scene` copies of the same authored scene. Substitute your paths below. Each version needs exactly one enabled launch root. The shipped `minimal.scene` and `system.scene` are companions, so they cannot serve as an upgrade pair.

```powershell
$pair = @{ Before = './before.scene'; Candidate = './candidate.scene' }
foreach ($tool in 'Compare-CustodyScene','Compare-JobSpawnScene') {
    $report = & "./Docs/Configuration/$tool.ps1" @pair
    $report | Format-List @{Label='Comparison';Expression={$tool}}, BeforeIssues, CandidateIssues
    $report.Changes | Format-Table -Wrap
}
```

Suppose the original map has one detention point `qa.cell`, one release point `qa.exit`, one public spawn and a Citizen spawn `qa.east`. The upgrade disables the parent of `qa.exit` alone and assigns `qa.east` to Courier.

| Report | Expected result | Operator decision |
| --- | --- | --- |
| [Custody](CustodyPolicy.md#compare-two-authored-scenes) | No row for the unchanged cell or public spawn. `qa.exit` shows `Disabled` and `CandidateIssues` includes `Missing Release marker`. | Keep the old version for a city requiring release placement. Inspect the parent and restore the intended release point before retesting. |
| [Job spawns](README.md#compare-job-spawns-across-map-versions) | `qa.east` shows `Reassigned` from `drn.citizen` to `drn.courier` with both enabled columns true. | Confirm the change was intended. If Citizen still needs this point, restore the assignment and rerun both comparisons. |

Read the issue lists even when both change tables are empty. Resolve any `Ambiguous` rows with the individual inspectors. A clean comparison cannot verify mounted content, positions or clearance. Continue with the [map-change checks](#change-maps-safely) and verify placement separately.

## Before a dedicated test

You can review the examples and run the [offline policy rehearsal](IndexedLocal.md) without starting a server. These checks leave the actual DATA location, network exposure and player connections unverified.

Before a local test launch, the coordinator must confirm both conditions in the [one-PC runbook](../QA/Runbook.md#one-pc-indexed-local-clients-qa-131).

- Verify that the engine writes to a separate, disposable DATA location with one host writer. Keep personal saves and production files outside it. Client indices do not establish DATA isolation.
- Verify independent network containment that prevents external access and public advertisement. Adding loopback leaves normal listeners in place.

If either check is unresolved, keep the dedicated test pending. For [two-client acceptance](../QA/Multiplayer.md#two-client-run-for-the-coordinator), verify two distinct identities on the host and confirm each keeps its identity on rejoin. Record the map, runtime version and UTC times with the host and client evidence.

## Prepare the server files

Use a fresh data location. If you find a previous installation, back up its settings and policies before editing. Keep player records and journals intact. The links below point to reference files in the project. The server reads the destination paths.

| Destination | First-install choice |
| --- | --- |
| `darkrp/settings.json` | For the setup below, use the [small-city preset](Presets/small-city.json) as the entire new file. Other fields inherit [built-in defaults](settings.example.json). Alternatively, leave it absent for default creation on first load. |
| `darkrp/maps/<id>.json` | Leave absent initially so the launch map inherits the operator file. |
| `darkrp/moderation-roles.json` | Leave absent or use the [unassigned example](moderation-roles.example.json). Every member list must be empty. Host status gives no automatic staff grants. |
| `darkrp/report-policy.json` | For an unstaffed city, use the [disabled example](report-policy.disabled.json) to avoid collecting reports nobody can review. Missing or invalid initial input leaves submissions enabled. |

Leave optional job approvals, shop and vehicle prices, staff messaging and other policies absent for this setup. Enabled module switches alone grant no approvals. See the [operator matrix](OperatorCommands.md) before adding a service.

## Check the first scene

After the dedicated gameplay scene initializes, run these commands in the **host console**.

```text
rp_settings_status
rp_settings_preview
rp_settings_doctor
```

1. Confirm `Map =` shows the intended loaded map ID. Stop if the map is missing, wrong or invalid, or there is no active snapshot. Follow the recovery steps below.
2. With the small-city preset and no override, expect `MaxProps = 20` and `DisconnectGraceSeconds = 90`. If you chose automatic defaults, compare status with the [full example](settings.example.json) instead.
3. Expect no effective changes and no missing module prerequisites for this setup. Neither check verifies staff assignments or report admission.

Once you have confirmed the empty assignments and disabled report file on disk, run the following separately on the host.

```text
rp_staff_reload
rp_reports_reload
```

Look for `Moderation assignments loaded.` and `Report admission policy loaded.` Verify the intended file contents too, since loading defaults can produce the same success messages. If either command fails, correct that file and retry before admitting players. Keep the disabled report file in place across restarts. See [roles](ModerationRoles.md) and [report admission](ReportPolicy.md).

For a [connected player check](OperatorCommands.md#player-checks), wait for a ready profile. In the **player console**, run `rp status` and check private replies (**P**). Allow at least 0.25 seconds between requests. Run `rp_shop 1` and expect `No products listed.` with no shop approvals.

## Check built-in roles and notices

Use a fresh play scene with no addon packs, no map override and no `darkrp/builtin-jobs.json` or [job switch override](JobSwitch.md#first-install). The Small city preset leaves Characters and Jobs enabled. Use the player console for these checks.

1. **Local roles.** The picker needs the current play scene's game manager. Open `rp_menu` or press **J** in `rp_help`. Under **Choose a job** (French **Choisir un métier**), expect **Citizen** and **Courier** (French **Citoyen** and **Coursier**). These are built-in jobs. Seeing both choices verifies the picker only. Neither grants a staff role.
2. **Local notices.** Close the picker and open `rp_notices`, or press **N** in the guide. With no mounted notices, expect **No local notices yet** (French **Aucun avis local**). If you see **Local notices unavailable** (French **Avis locaux indisponibles**), discovery failed. Check the mounted packs and reopen `rp_notices`. Reading a nearby map board requires a connection and a marked target. See [noticeboard interaction](../NoticeboardInteraction.md).
3. **Connected roles.** Once a test player has spawned with a ready profile, check the job at the start of the `rp status` reply for Citizen. Run `rp courier`, confirm Courier with `rp status`, then run `rp citizen` and confirm the return. Allow at least 0.25 seconds between requests and check private replies (**P**) for each response. This checks [built-in admission](BuiltinJobs.md) without starting a delivery.

## Check the city guide and language

**Local check.** In a play scene you can verify the guide labels and search offline. Opening the guide alone gives no evidence of a host connection.

1. Choose English or French in the test player's s&box language settings. Each client selects its own language. Leave the host files unchanged.
2. Enter `rp_help` in the player console. Expect **City guide** in English or **Guide de la ville** in French. The spaced command `rp help` requires a connection and requests basic job and delivery help from the host.
3. Search for `rp_agenda` and select **Jobs** or **Métiers**. Find **Read agenda** or **Lire les consignes**. The **J** shortcut opens the separate `rp_menu` picker for jobs and routes.

**Connected check.** After connecting or reconnecting, reopen `rp_help` and select the Jobs topic again.

1. With a ready character, choose **Read agenda** or **Lire les consignes**. This closes the guide and clears any draft job application.
2. Press **P** to check private replies. On this fresh setup with a ready character and successful job discovery, expect `No approved agenda for your current job.` The player can also enter `rp_agenda` directly without arguments.

The small-city preset inherits enabled `Modules.Characters` and `Modules.Jobs`. To try a reviewed brief, follow the [Harbor agenda walkthrough](JobAgendaApprovals.md#review-harbor). Changing the guide language leaves the approved instructions unchanged.

## Change maps safely

For an optional [Small city and Harbor walkthrough](Presets/README.md), first verify Small city without a map override. Then back up the selected map’s file if present and copy [Harbor](Maps/harbor.json) to `darkrp/maps/<id>.json` using the ID from `rp_settings_status`. Preview and reload before checking the result. This changes settings for the loaded map without switching maps.

1. Record `rp_settings_status` and back up the operator file and each map’s own override, including whether it was absent. Keep the current map’s file under its own ID.
2. If the destination needs overrides, check the [map ID rules](README.md#map-selection-and-overrides) and validate the proposed file against the [settings schema](settings.schema.json). If the reported ID is `drn.old-town`, the [Old town example](Maps/old-town.json) belongs at `darkrp/maps/drn.old-town.json`. This is an illustrative ID. For a numeric ID use the exact decimal digits as the filename stem.
3. For a replacement version, [compare both scene inventories](#review-a-replacement-map-offline) first. Use the host’s normal map-change procedure. Settings commands cannot select a map. A preview before the change checks the currently selected map. It cannot test the destination’s effective settings.
4. After scene initialization, run `rp_settings_status` again. The [host selection code](../../Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs) requires exactly one loaded launch map. Verify its actual ID, including after any fallback. With the small-city file and Old town override, expect `MaxProps = 12`, `Modules.Building = disabled` and inherited `DisconnectGraceSeconds = 90`.
5. Run `rp_settings_preview` and `rp_settings_doctor`. Recheck the empty roles and disabled reports in the new scene. If the selected ID or effective values are wrong, resolve them before opening the city.

## Recover a rejected edit

**Saved files** describe the next candidate. **Active settings** are the last successful snapshot for the selected map. The host applies defaults first, then the operator file, then the map override. Both files must validate when present.

- On the **same map**, a failed reload keeps the whole previous snapshot. Check `rp_settings_status` before assuming an edit took effect.
- On **first load or a map change**, a failed selection has no usable previous-map snapshot. A missing, ambiguous or invalid launch map needs a valid scene selection before file reload can work. Editing a filename alone cannot fix that.
- For a **valid selection with invalid files**, restore the known-good operator file and the override for this map only. If the map previously had none, back up and remove the new override. Check [rejection reasons](README.md#diagnose-a-rejected-load) for invalid JSON, duplicate fields or storage failures.

Run `rp_settings_preview` and review the changes and candidate warnings. Without an active snapshot it can validate the files but cannot show a diff. Once the candidate is correct, run `rp_settings_reload` and look for `DarkRP settings reloaded.` Recheck status and doctor. Reload reads the files again, so repeat preview after any intervening edit.

## Choose the right reset

| Intended result | What to change and verify |
| --- | --- |
| Inherit operator values on this map | Remove the override or use `{}` there, then preview and reload. A blank file is invalid. |
| Restore built-in settings | Use `{}` in the operator file and clear any selected-map overrides. After a successful load, deleting the operator file causes a reload failure. |
| Clear staff assignments | Use `{}` or remove the roles file, then confirm a successful `rp_staff_reload`. A rejected edit can leave previous grants active. |
| Keep reports closed | Keep the disabled example and confirm `rp_reports_reload`. Loading `{}` enables submissions. Deleting an already loaded policy can leave the previous policy active. |

After the Harbor exercise, run `rp_settings_status` after each successful reload. Clearing only Harbor restores Small city with `MaxProps = 20`, `DisconnectGraceSeconds = 90` and `DeliveryPay = 75`. Resetting both layers restores the built-in values of 50, 180 and 75 respectively. If you started with custom settings, restore the backups to recover those values.

Main settings reloads leave separate policies alone. Restoring configuration does not undo profile changes, payments or saved ownership.
