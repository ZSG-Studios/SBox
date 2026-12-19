# City charter suggestions

Copy [Reedport](../../Examples/Addons/Reedport) into a separate addon project. Give the package a unique organization and identifier, set `Metadata.ParentPackage` to your game package ID and list each asset path relative to `Assets` on its own line in `Resources`. Use distinct paths across packs so one file cannot hide another before discovery.

Each public `.drnlaw` has two author fields. For example, [the arcade suggestion](../../Examples/Addons/Reedport/Assets/reedport/charter/arcade.drnlaw) contains

```json
{
  "TemplateId": "reedport.arcade",
  "SuggestedText": "Market stalls must leave the blue tile path through Reedport Arcade clear for pedestrians."
}
```

- Keep the ID stable. Join two parts matching `[a-z][a-z0-9_]{0,31}` with one dot. Reserve your own pack prefix.
- Supply one NFC-normalized line of 1–512 UTF-16 units. Use single ordinary spaces between words. Omit leading and trailing spaces, angle brackets, controls, format characters and unpaired surrogates. Render suggestions as plain text.

## Generate a private charter suggestion

Run [New-LawTemplatePack.ps1](New-LawTemplatePack.ps1) from the game root in PowerShell 7.4+ on Windows. Keep [Write-LocalPack.ps1](Write-LocalPack.ps1) beside the generator as described in the [author index](README.md#local-pack-generators). Use an existing, exclusive disposable workspace on a fixed local drive. The example creates one under your temporary directory. Check first that the path is private, unlinked and outside the checkout, installation and mount folders on this PC.

```powershell
$ErrorActionPreference = 'Stop'
$workspace = Join-Path ([IO.Path]::GetTempPath()) ("charter-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace | Out-Null
$fields = @{
    Workspace = $workspace
    TemplateId = 'rosequay.path'
    SuggestedText = 'Keep the path beside the rose garden clear.'
}
$folder = & ./Docs/Addons/New-LawTemplatePack.ps1 @fields
$manifest = Get-Content -LiteralPath "$folder/rosequay_charter.sbproj" -Raw | ConvertFrom-Json
if ($manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $manifest.Resources -cne 'rosequay/charter/path.drnlaw') { throw 'Check the manifest' }
$asset = Join-Path "$folder/Assets" $manifest.Resources
$suggestion = Get-Content -LiteralPath $asset -Raw | ConvertFrom-Json
if ($suggestion.TemplateId -cne $fields.TemplateId -or
    $suggestion.SuggestedText -cne $fields.SuggestedText) { throw 'Check the suggestion' }
$suggestion
```

Expect a `local.rosequay_charter` manifest and one asset containing only `TemplateId` and `SuggestedText`. A second attempt with the same prefix refuses the existing folder. Use a fresh workspace for revisions. The generator rejects `Rosequay.path` and text with double spaces. The [catalog](../../Code/Roleplay/Extensions/LawTemplateCatalog.cs) rejects two definitions of `rosequay.path` together, even with identical text.

For an offline check with no private approvals, run the following in the same session. Keep [PolicyReaders.Private.ps1](../Configuration/PolicyReaders.Private.ps1) beside the comparison script in `Docs/Configuration`.

```powershell
$empty = './Docs/Configuration/law-template-approvals.empty.json'
& ./Docs/Configuration/Compare-LawTemplateApprovals.ps1 -Before $empty -Candidate $empty -Suggestions @($asset)
```

Expect `Unreviewed` for `rosequay.path`. A valid empty review file grants no approval. Keep [operator reviews](../Configuration/LawTemplateApprovals.md) outside the pack. Discard only the disposable workspace when done. This exercise ends before mounting or enactment.

## Resolve against current mounts

After mounting finishes, call `DarkRPNext.LawTemplateCatalog.TryDiscover(out var templates, out var error)`. For an explicit resource sequence use `TryBuild(resources, out var templates, out var error)`. Each success returns a read-only snapshot ordered by ordinal ID, including an empty list when no templates remain.

1. Mount Reedport. Expect `reedport.arcade` and `reedport.ferry`. Save references by ID, never by list position.
2. Add a second file at a distinct path with the same ID, even with identical wording. Discovery returns false, an error and an empty list. Invalid entries also reject the entire candidate. Disable suggestions, correct the conflicting pack and discover again. Load order cannot select a winner.
3. Remove Reedport and repeat discovery. Discard the prior snapshot and clear any selection whose exact ID is missing. Display “Suggestion unavailable” or hide the entry. Never substitute cached wording or another template. Old snapshots retain their copied strings until callers release them.
4. Remount and rediscover. Resolve the ID again and show the current wording for review.

Discovery alone changes no laws. The dedicated host reviews exact wording and [enacts a template](../Laws.md) with `rp_law_enact reedport.arcade`. Host policy can impose a shorter limit. Enacted text survives pack edits or removal until repeal or scene end.

## Read active laws from a client menu

Compile this snippet with [CivicActions](../../Code/Roleplay/Api/CivicActions.cs) in the client. Keep Reedport data-only. Create one `ReedportMenu` per page, passing a guard for that exact view, local session and language. Bind `AddButtons` once. Give the results their own container so `clearRows` leaves the page button intact. Dispose the menu on navigation, language change or close. Opening a page sends nothing.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public sealed class ReedportMenu( int page, Func<bool> currentView ) : IDisposable
{
	private IDisposable request;
	private object revision;
	private bool disposed;

	public void AddButtons( Action<string, Action> addButton, Action clearRows,
		Action<string, Action> addRow, Action<string> status )
	{
		addButton( $"Active laws • {page}", () =>
		{
			if ( disposed || !currentView() ) return;
			var visit = revision = new object();
			bool Current() => !disposed && currentView() && ReferenceEquals( visit, revision );
			request?.Dispose();
			clearRows();
			status( "Waiting for active laws…" );
			if ( !Current() ) return;
			var sent = CivicActions.TryRequestLawChoices( page, ids =>
			{
				if ( !Current() ) return;
				status( ids.Count == 0 ? "No laws on this page." : "Choose a law to read." );
				foreach ( var id in ids )
				{
					if ( !Current() ) return;
					addRow( id, () =>
					{
						if ( Current() ) CivicActions.TryRequestLaw( id );
					} );
				}
			}, out request );
			if ( !sent && Current() ) status( "Page unavailable." );
		} );
	}

	public void Dispose()
	{
		disposed = true;
		revision = null;
		request?.Dispose();
		request = null;
	}
}
#endif
```

Click **Active laws** for up to three IDs in enactment order on pages 1 through 9999. Leave at least 0.25 seconds between reads. Click a returned ID for the host’s current text or an inactive reply. Repeal can shift page positions, so each row keeps its exact ID. Refreshing the page retires the old rows. The separate `TryRequestLawIndex` text index still uses four IDs per page.
