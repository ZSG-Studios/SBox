# Validate a pack dependency order

[Rp.Server.TryGetPackOrder](../../Code/Roleplay/Extensions/PackOrder.Server.cs) checks a complete candidate batch supplied by compiled code on a dedicated host. It reads only the supplied bytes. It opens no files, consults no registry and changes no game state. Success cannot establish which packs are installed, mounted, trusted or approved.

## Version 1 input

Use the existing [version 1 reader format](../../Code/Roleplay/Extensions/PackManifestReader.Server.cs) unchanged. Each object has one unique `PackId` and a list of direct prerequisite IDs. All IDs follow the [canonical addon grammar](README.md#canonical-addon-ids). Use an empty list for a standalone pack. The limits are 128 records and 1,024 total dependency entries per batch.

Encode this JSON array as UTF-8 without a byte order mark. Keep it separate from `.sbproj` manifests and resource lists. Existing companion packs still require separate mounts and approvals.

```json
[
  { "SchemaVersion": 1, "PackId": "city.vendor", "Dependencies": ["city.goods"] },
  { "SchemaVersion": 1, "PackId": "city.signs", "Dependencies": [] },
  { "SchemaVersion": 1, "PackId": "city.goods", "Dependencies": [] }
]
```

The entire batch is limited to 131,072 bytes and three nesting levels. Each object requires exactly the three case-sensitive fields shown. Use the integer `1` for the version and a string array for dependencies. Duplicate or unknown keys, nulls, comments, trailing commas and extra JSON values are invalid. An empty array `[]` is valid. Missing bytes or blank text fail.

## Check a local manifest offline

Save the JSON above as `batch.json` in a private scratch folder on a fixed local Windows drive. Use a path without links. From the trusted game checkout root, run [Get-PackOrder.ps1](Get-PackOrder.ps1) with PowerShell 7.6 or later. Substitute your actual file path.

```powershell
pwsh -NoProfile -File ./Docs/Addons/Get-PackOrder.ps1 -Manifest 'C:\Scratch\batch.json'
```

Expect one ID per line in this order, `city.goods`, `city.signs`, then `city.vendor`. A valid empty batch produces no lines and exits successfully. Invalid input produces a diagnostic, a nonzero exit code and no IDs. Check `$LASTEXITCODE` before using the output.

Keep the [local adapter](Private/LocalPackOrder.cs) and production sources in their checkout locations. The command compiles the adapter, ID checks, reader and validator in memory. The manifest supplies data only. This check neither examines installed packs nor mounts content. The dedicated API below still requires a host.

## Rehearse an explicit project set

In PowerShell 7.6+ on Windows, follow [Elmbridge steps 1 and 2 and its first inventory block](Elmbridge.md#inventory-the-public-files). Keep the same session. The following block writes one new dependency file in that disposable workspace, outside both projects. [Test-PackSet.ps1](Test-PackSet.ps1) reads it and the supplied projects without changing them.

```powershell
$batch = Join-Path $workspace 'elmbridge-dependencies.json'
@'
[
  {"SchemaVersion":1,"PackId":"local.elmbridgeagenda_briefs","Dependencies":["local.elmbridge_jobs"]},
  {"SchemaVersion":1,"PackId":"local.elmbridge_jobs","Dependencies":[]}
]
'@ | Out-File -LiteralPath $batch -Encoding utf8NoBOM -NoClobber
$rehearse = './Docs/Addons/Test-PackSet.ps1'
& $rehearse -Manifest $batch -Project @($briefProject, $jobProject)
```

Expect `local.elmbridge_jobs` (Job) followed by `local.elmbridgeagenda_briefs` (JobAgenda). Both rows have content ID `elmbridge.archivist`. Use each project's exact `Org.Ident` as its dependency `PackId`. The command requires one project per record and one record per project. It preserves resource order within each project.

Try these calls individually. Each should stop with an error and no inventory rows.

```powershell
& $rehearse -Manifest $batch -Project @($briefProject)
& $rehearse -Manifest $batch -Project @($jobProject, $briefProject, $jobProject)
```

The first omits the provider project. The second repeats a project. To recover, rerun only the original two-project call. The [inventory check](Get-PackInventory.ps1) also rejects duplicate project identities, repeated content IDs within a resource type and shared asset paths. This rehearsal covers listed data resources only. It cannot infer missing dependency declarations from content, validate gameplay fields or establish installation or approval.

## Compare complete sets

After the successful Elmbridge rehearsal, keep the same session. Create a revised companion in a new scratch folder. Supply both dependency manifests to [Compare-PackInventory.ps1](Compare-PackInventory.ps1). Here the dependency graph stays the same, so both arguments use the same file.

```powershell
$revisionRoot = Join-Path $workspace 'brief-revision'
New-Item -ItemType Directory -Path $revisionRoot -ErrorAction Stop | Out-Null
$revision = & ./Docs/Addons/New-JobAgendaPack.ps1 -Workspace $revisionRoot -JobId 'elmbridge.archivist' -Instructions 'Start at the archive desk. File returns by shelf number.'
$updated = Join-Path $revision 'elmbridgeagenda_briefs.sbproj'
$compare = './Docs/Addons/Compare-PackInventory.ps1'
$sets = @{
    BeforeManifest = $batch
    Before = @($jobProject, $briefProject)
    AfterManifest = $batch
    After = @($updated, $jobProject)
}
$report = & $compare @sets
$report.Packs | Format-Table
$report.Resources | Format-Table
```

Expect both pack positions to stay unchanged. Only the JobAgenda resource shows `Changed`. The comparison rehearses both complete sets before returning one report. Try omitting the required provider from the replacement.

```powershell
$invalid = $sets.Clone()
$invalid.After = @($updated)
& $compare @invalid
```

Expect a missing project error for `local.elmbridge_jobs` and no report. The previous `$report` still describes the successful comparison. Rerun with `@sets` to recover.

For a different graph, supply a separate candidate JSON file. Pack rows are sorted by ID. Compare one-based positions to see the resolved order. `Reordered` includes shifts from insertions or removals. An edge edit that leaves positions unchanged is invisible. A valid provider replacement shows the old pack as `Removed` and its successor as `Added`. Check `BeforePackId` and `AfterPackId` even for identical resource paths and bytes. To retire the entire set, pair a file containing `[]` with `-After @()`. These results describe local inputs only.

## Compiled example

Compile this helper in a trusted `.Server.cs` file with the game SDK and `SERVER` defined. Pass the bytes above to `PackPreview.Describe(utf8)` on the dedicated host game thread.

```csharp
using DarkRPNext.Api;

internal static class PackPreview
{
    internal static string Describe( byte[] utf8 )
    {
        if ( !Rp.Server.TryGetPackOrder( utf8, out var order, out var error ) )
            return error;

        return order.Count == 0 ? "No packs." : string.Join( ", ", order );
    }
}
```

Expect `city.goods, city.signs, city.vendor`. The [validator](../../Code/Roleplay/Extensions/PackDependencyValidator.Server.cs) selects the lowest ordinal ID among ready packs at each step. Success returns true, a detached `IReadOnlyList<string>` and a null error. The result remains valid after the parser is disposed or the input buffer is reused. There is no handle to retain or dispose.

## Failure and recovery

Missing input or dependency lists, unsupported versions, malformed IDs, repeated packs, repeated edges, absent prerequisites, self-dependencies, cycles and exceeded limits reject the entire candidate. The reader returns an empty list and a bounded diagnostic on failure. For structurally valid JSON, the dependency validator reports graph errors independently of input order. A cycle diagnostic names the first blocked ID in ordinal order. A blocked pack can depend on a cycle without belonging to it.

Outside a dedicated host, the server call returns false before parsing, with an empty order and a host diagnostic. The API is absent from client builds. Branch on the boolean result and reserve the diagnostic for the author. Its wording can change.

For example, remove the `city.goods` object while retaining the vendor's reference. Expect false, no partial order and a diagnostic naming the missing dependency and its consumer. Restore the provider or retire the dependent, then validate the full batch again. Validation never activates a pack.

## Declare what a mounted pack needs

A pack that only works beside other packs ships one `.drnpack` resource ([PackResource](../../Code/Roleplay/Extensions/PackResource.cs)) under its own asset folder: `SchemaVersion` 1, its `PackId` and the `PackId`s in `Dependencies`. It is optional. Packs without one behave as before.

The host checks all mounted declarations together each time it loads jobs, products, vehicles, noticeboards, law templates or civic proposals. A dependency cycle, a prerequisite with no declaration of its own, a duplicate pack ID, a malformed ID or an unknown version rejects those catalogues. The error starts with `Addon packs:` and is shown in the log and on the staff Addons list. Because a prerequisite is known only by its declaration, every pack named in `Dependencies` needs a `.drnpack` too. Property groups and job agendas are not checked.

The offline manifest tools above are separate and unchanged.
