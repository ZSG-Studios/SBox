# Noticeboard interactions

Copy `Examples/Addons/Quayside` as a separate content project. Set a unique project identity, update the asset path and `Resources` together, and match `Metadata.ParentPackage` to the game release. The sample targets `local.darkrp_next`.

Each `.drnboard` contains a public prompt, heading and message. Open `rp_notices` to browse local content. For a [nearby map read](../NoticeboardInteraction.md), the host checks the actor and target separately. There are no callbacks, commands or rewards in the definition.

| Field | Version 1 rule |
| --- | --- |
| SchemaVersion | Integer 1 |
| BoardId | Two dot-separated parts, each matching `[a-z][a-z0-9_]{0,31}` |
| Prompt | Up to 48 UTF-16 units |
| Heading | Up to 80 UTF-16 units |
| Message | Up to 512 UTF-16 units |

Use nonblank plain text without surrounding whitespace, control characters, line or paragraph separators, or angle brackets. Render as text.

## Generate a private data pack offline

Use [New-NoticePack.ps1](New-NoticePack.ps1) from the game root in PowerShell 7.4+ on Windows. Supply an existing, exclusive disposable workspace on a fixed local drive outside game, installation and mount folders. The example creates one under your temporary directory. First check that location meets these conditions. Linked directories are refused.

```powershell
$ErrorActionPreference = 'Stop'
$workspace = Join-Path ([IO.Path]::GetTempPath()) ("boards-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace | Out-Null
$notice = @{
    Workspace = $workspace
    BoardId = 'birchwalk.books'
    Prompt = 'Read the book list'
    Heading = 'Book swap'
    Message = 'Bring a book to the green table.'
}
$folder = & ./Docs/Addons/New-NoticePack.ps1 @notice
$project = Get-Content -LiteralPath "$folder/birchwalk_notices.sbproj" -Raw | ConvertFrom-Json
$board = Get-Content -LiteralPath "$folder/Assets/$($project.Resources)" -Raw | ConvertFrom-Json
if ($project.Metadata.ParentPackage -cne 'local.darkrp_next' -or $board.BoardId -cne $notice.BoardId -or
    $board.Prompt -cne $notice.Prompt -or $board.Heading -cne $notice.Heading -or
    $board.Message -cne $notice.Message) { throw 'Check generated pack' }
$board
```

Expect two files under `birchwalk_notices`. The local addon manifest points to `Assets/birchwalk_notices/boards/notice_books.drnboard` relative to the pack root. The first ID part determines the folder and package identity. A second run with the same prefix in that workspace must fail without overwriting either file. Choose a unique prefix for an independent pack. The helper checks this input only. A combined catalog can still reject duplicate IDs.

Keep the files private. This creates no mount, map marker, reader script or published package. To undo the exercise, discard only your disposable copy. The following gameplay scenarios are separate from offline generation.

### Rehearse a text-only upgrade

Continue in the same PowerShell session after generating Birch Walk. Keep the original folder intact. Create a separate revision workspace and change just the heading. The folder name `revision-2` is a private label. Both manifests still identify `local.birchwalk_notices`, both assets use `birchwalk.books` and both keep schema 1.

```powershell
$revision = $notice.Clone()
$revision.Workspace = Join-Path $workspace 'revision-2'
New-Item -ItemType Directory -Path $revision.Workspace -ErrorAction Stop | Out-Null
$revision.Heading = 'Saturday book swap'
$nextFolder = & ./Docs/Addons/New-NoticePack.ps1 @revision
$manifest = 'birchwalk_notices.sbproj'
if ((Get-FileHash "$folder/$manifest").Hash -cne (Get-FileHash "$nextFolder/$manifest").Hash) {
    throw 'Unexpected manifest change'
}
$relative = "Assets/$($project.Resources)"
$original = Get-Content -LiteralPath "$folder/$relative" -Raw | ConvertFrom-Json
$updated = Get-Content -LiteralPath "$nextFolder/$relative" -Raw | ConvertFrom-Json
foreach ($key in 'SchemaVersion','BoardId','Prompt','Message') {
    if ($original.$key -cne $updated.$key) { throw "Unexpected change to $key" }
}
if ($original.Heading -cne $notice.Heading -or $updated.Heading -cne $revision.Heading) {
    throw 'Check both headings'
}
"$($updated.BoardId) — $($original.Heading) -> $($updated.Heading)"
```

Expect `birchwalk.books — Book swap -> Saturday book swap`. Select a single pack folder for each read. Scanning the whole workspace now includes two definitions of the same notice.

The commands compare files. In an offline catalog rehearsal, supply the following definitions to a fresh [noticeboard catalog](../../Code/Roleplay/Extensions/NoticeboardCatalog.cs) each time. Keep any unrelated notices unchanged.

| Birch Walk input | Result for `birchwalk.books` |
| --- | --- |
| Original, even after generating the revision | Book swap |
| Both versions together | Duplicate ID, entire candidate rejected |
| Revision only | Saturday book swap |
| Neither version | No entry |
| Original only after rollback | Book swap |

To roll back, select `$folder` again, exclude `$nextFolder` and rebuild. Check the heading on the new result. Previously returned snapshots retain their original text. This exercise cannot establish live rediscovery or refresh an open reader.

## Check your first notice

1. **Browse locally.** In a focused game scene on a client with [Quayside](../../Examples/Addons/Quayside) already available, open `rp_notices` while disconnected. Under **Local notices**, use Left or Right to find `quayside.market`. Select **Read the market notice** or press Enter to reveal **Lost and found at the night market**. Enter returns to the prompt. Local browsing needs no host, script or map marker. For the [adapted copy](README.md#make-a-local-copy), look for `canopy.market` and **Market moved indoors** instead.
2. **Check removal.** An open browser can keep showing its original text. Close and reopen `rp_notices` after removing the pack. Its ID should disappear. Remount one copy and reopen to see its current wording.
3. **Read nearby.** While disconnected, **Read nearby board** leaves the window open with a connection hint and sends nothing. After joining or reconnecting, aim at a [marked map target](../NoticeboardInteraction.md) within 110 units of your eyes. Reopen `rp_notices` and choose **Read nearby board**, or enter `rp_read` directly. The connected button closes the window and requests a private host read of the target under your aim. The selected local page has no effect on that request.
4. **Try a scripted preview separately.** Quayside has no shortcut. With [Pine Steps](#scripted-preview-with-pine-steps) installed, close the browser and open rp_notice_preview in connected gameplay. The card draws locally without a host read. Keeping rp_notice_preview open through a disconnect or removal of all eligible boards leaves it blank. Close and open again after reconnect or remount. If another eligible reader remains during removal, its card can continue.

## Read the city event from a client menu

For a connected client, call `AddEventButtons` once when building the Quayside menu. Compile this snippet with the client game code. Keep the Quayside pack data-only. These actions target the current city event regardless of the selected local notice or the board under your aim.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class QuaysideMenu
{
	public static void AddEventButtons( Action<string, Action> addButton, bool french = false )
	{
		addButton( "City event (English)", () => CityGuide.RequestCityEvent() );
		addButton( "City event (French)", () => CityGuide.RequestCityEvent( french: true ) );
		addButton( "Meeting place (English)", () => CityGuide.RequestEventVenue() );
		addButton( "Meeting place (French)", () => CityGuide.RequestEventVenue( french: true ) );
		addButton( french ? "Vérifier ma participation" : "Check attendance", () => CityGuide.RequestEventAttendance( french ) );
		addButton( french ? "Participer à l’événement" : "Join city event", () => CityGuide.JoinCityEvent( french ) );
		addButton( french ? "Rejoindre la liste d’attente" : "Join waiting list", () => CityGuide.RequestEventWaitlist( french ) );
		addButton( french ? "Quitter l’événement" : "Leave city event", () => CityGuide.LeaveCityEvent( french ) );
	}
}
#endif
```

Bind each callback to a player click. Opening the menu or switching local notices sends nothing. Choose **Meeting place** in either language to request the venue separately without joining the event or its waiting list. The language choice applies to that request only.

Pass `french: true` for French attendance buttons and replies. **Check attendance** requests your status only. **Join city event** asks for a seat once. If the event is full, never retry or join the queue automatically. The player can choose **Join waiting list**. The host may promote a waiting player when a seat opens. Check attendance again explicitly to confirm a seat. **Leave city event** requests withdrawal. Wait for the private reply before changing the displayed state.

### Read the current event in a compiled server addon

Compile this helper as `QuaysideEvent.Server.cs` alongside the game. Call `QuaysideEvent.Read( scene, french: true )` on demand with the current dedicated gameplay scene. Pass `false` for English. French falls back to English when the translation is absent.

```csharp
using DarkRPNext.Api;

namespace CityExamples;

public static class QuaysideEvent
{
	public static string Read( Scene scene, bool french )
	{
		if ( !Rp.CityEvents.TryGet( scene, french, out var info ) ) return null;
		var summary = $"{info.Message} ({info.RemainingSeconds}s)";
		if ( Rp.CityEvents.TryGetVenue( scene, french, out var venue ) )
			summary += $" — {venue}";

		if ( Rp.CityEvents.TryGetSignupRemaining( scene, out var seconds ) )
		{
			if ( seconds == 0 )
				summary += french ? " · Inscriptions closes." : " · Signups closed.";
			else
				summary += french
					? $" · Inscriptions encore ouvertes pendant {seconds} s. Place non garantie."
					: $" · Signups close in {seconds}s. A seat is not guaranteed.";
		}

		if ( !Rp.CityEvents.TryGetVolunteerMinimum( scene, out var minimum ) ) return summary;
		var people = french
			? (minimum == 1 ? "volontaire" : "volontaires")
			: (minimum == 1 ? "volunteer" : "volunteers");
		return summary + (french
			? $" · Participation facultative. Le tirage nécessite au moins {minimum} {people}."
			: $" · Attendees can opt in. The draw requires at least {minimum} {people}.");
	}
}
```

With a public meeting place, the example shows `Market (30s) — Dock`. If the venue is unavailable, it keeps `Market (30s)`. The optional hint appears only while the event accepts volunteers. It says nothing about any player’s attendance or consent. Volunteering requires a separate choice by a seated attendee.

With attendance enabled, omitting `SignupSeconds` or setting it to zero keeps signup open through the event. This configuration value differs from a successful API read of zero, which means signup has closed.

The first countdown is the event duration remaining. The second covers new signups only. For example, `Market (24s) · Signups close in 4s. A seat is not guaranteed.` can become `Market (20s) · Signups closed.` while the event continues. If the signup read returns false, omit that hint. Rebuild the line on demand and clear it when `Read` returns null. No roster, capacity or individual status is needed. Existing waitlisted players may still be promoted after signup closes.

`TryGetVolunteerMinimum` returns the configured requirement only while the draw is open. For example, “The draw requires at least 2 volunteers” appears even when nobody has opted in. The API never reports how many people have volunteered. Use `Rp.CityEvents.IsVolunteerDrawOpen( scene )` if you only need the open state.

These reads are independent snapshots. Replace the whole line on each read so the hint disappears after the draw. Clear the display on a null result, including after stop, expiry or scene replacement. No read exposes the roster or enrolls a player.

## Compiled registration

Copy [LibraryNotices.cs](../../Examples/Addons/Compiled/LibraryNotices.cs) into a source module built with the game. Keep it outside the Workshop asset pack. The caller owns the contributor list and the resulting view. Pass the current module state into this helper after mounts complete.

```csharp
static bool TryRefreshNotices( bool libraryEnabled,
    out System.Collections.Generic.IReadOnlyList<DarkRPNext.NoticeboardDefinition> boards,
    out string error )
{
    var entries = new System.Collections.Generic.List<DarkRPNext.NoticeboardDefinition>();
    if ( libraryEnabled ) CityExamples.LibraryNotices.Register( entries );
    return DarkRPNext.NoticeboardCatalog.TryDiscover( entries, out boards, out error );
}
```

`Register` appends one value to the supplied list. It creates no global registration or disposal handle. Before rebuilding, drop retired contributors and discard the old input list. Pass `false` after disabling the library, or remove the call if removing its source. Never seed the next list from a previous snapshot. The stock `rp_notices` browser and `rp_read` host path supply empty compiled lists. Adding the library to your own view does not change either one.

Use `NoticeboardCatalog.TryBuild(definitions, out boards, out error)` for explicit definitions without discovery. Neither method stores state.

The catalog checks definitions in ordinal ID order. A duplicate rejects the entire candidate, even when both definitions match. For multiple collisions the first colliding ID in sorted order determines the error when all entries are otherwise valid.

### Failed rediscovery

Check the return value before using `boards`. A successful empty list means discovery completed with no definitions. A failed lookup, interrupted enumeration or invalid definition returns `false`, an empty list and a diagnostic. Clear any current prompt or selection and suspend reads until a fresh discovery succeeds. Correct conflicts or wait for mounts to settle before retrying.

An earlier snapshot can still contain readable text after removal. Keep it only for historical comparison. `NoticeboardBinding.TryResolve` checks the supplied list and markers without consulting the resource library, so even a successful lookup against an old list cannot confirm a current mount. The local `rp_notices` browser takes a snapshot on open. Close and reopen it after changing packs.

## Scripted preview with Pine Steps

Copy [Pine Steps](../../Examples/Addons/PineSteps) into a separate addon project. Give the pack a unique identity, script class and asset paths. List both the public script and notice in the manifest. Keep the ID in [the reader](../../Examples/Addons/PineSteps/Assets/pinesteps/PineStepsReader.csx) identical to the [asset ID](../../Examples/Addons/PineSteps/Assets/pinesteps/garden.drnboard). A scene-owned listener opts in with this call during local update.

```csharp
DarkRPNext.NoticeboardPresentation.DrawHeldPreview( Scene, "pinesteps.garden", this );
```

Call from a scene-owned `StartUpdate` listener at order 0. Each `DrawHeldPreview` call registers the exact ID for that update. Repeated requests for one ID count once. The scene's `NoticeboardPreviewSystem` scans mounted notices once at `FinishUpdate` and draws at most one rp_notice_preview card. The installed engine caches the mounted list by index version. A second lookup checks that the same list is still current without enumerating it again. An index change during discovery cancels that frame. Compiled definitions are excluded. An ID with zero or multiple assets is unavailable, even if one duplicate is invalid. Other IDs remain eligible. Use distinct paths to avoid shadowing. ID uniqueness does not authenticate the publisher.

Pass the concrete reader instance as `this`. The preview checks rp_notice_preview and verifies the exact scene system at submission and again during rendering. Removing or replacing a reader before arbitration withdraws its request immediately. A replacement must submit for itself. Other live readers remain eligible, including a second reader requesting the same ID. No unregister call is needed. Only the selected ID persists between updates. A new scene starts with its own selection.

The older two-argument `DrawPreview(scene, boardId)` remains available for requests without a reader identity. Those requests expire at the end of the update and cannot detect reader withdrawal. The three-argument `DrawPreview(scene, boardId, this)` checks reader lifetime and preserves the original open-preview behavior. For a fresh open of rp_notice_preview after an interruption, update the compiled parent first and use `DrawHeldPreview` in both packs. The hold continues while the scene has a selected card and the audience stays current.

The local card requires a focused active gameplay scene, no current or pending UI input focus, a valid camera and at least 320 × 240 pixels. Schema 1 and the plain text rules above apply with tighter caps of 48 UTF-16 units for prompt, 32 for heading and 96 for message. Check wrapping on small screens. No server action, marker, permission or reward is involved.

### Script compatibility

Keep each reader in its own pack with its board. The game must supply the compiled `DarkRPNext.NoticeboardPresentation` adapter before scripts run. The packs do not reference each other. Rebuild [private stages and overlays](ReleaseChecklist.md#disposable-public-overlays) after a reader revision.

The installed `ScriptSystem.Network.cs` selects ordinary `.csx` paths for the host's shared script snapshot and excludes `.server.csx` case-insensitively. All four reader paths qualify. Keep the source public and check that each corresponding board asset arrives separately on late join.

The installed engine reports `Networking.IsHost` while offline, including after disconnect. Skip editor scenes and active hosts (`Networking.IsActive && Networking.IsHost`) at construction. A scene created before joining needs its listener later. The installed script resolver exposes these checks but cannot resolve `Application.IsDedicatedServer`. Qualify `GameObjectSystem.Stage.StartUpdate` because a bare `Stage` can resolve to the rendering enum.

All four readers check `Networking.IsClient` each update. This can become true during the handshake. The compiled adapters require both `Connection.Local` and `Connection.Host` to be active before displaying anything. rp_notice_preview checks again at frame end. On a clean client hold the key across join and disconnect. Expect no card until both endpoints connect, no stale card on departure and one card after reconnect when you press the key again. [Alder Yard](AlderYard.md#input-and-lifetime) requires a fresh open of rp_notice_toggle alder after interruption.

**Offline evidence.** All four scripts compiled against installed assemblies. Breen 1.0.12 with the installed resolver ran offline callbacks with null scenes. Loading Ash Pier then Pine Steps, removing the first and adding it back produced no diagnostics in either order. Both load orders also passed removal, rollback to the previous Ash, Pine and Bell scripts, and restoration against the updated parent. A missing parent method failed at invocation. Separate simulated scenes covered delayed connections and disconnect before rp_notice_preview rendering. Live scene creation, packaged script delivery, input, drawing and hot unload still need client verification.

### Two independent readers

1. Mount Pine Steps and [Ash Pier](../../Examples/Addons/AshPier) in either order. The [pier reader](../../Examples/Addons/AshPier/Assets/ashpier/AshPierReader.csx) independently registers `ashpier.tides`. Run **rp_notice_preview**. The first eligible ID in ordinal order wins, so expect **Ash Pier tide walk**. Run **rp_notice_next** while previews are open to see **Pine Steps seed exchange**. Tap again to wrap. The selected ID stays selected while eligible.
2. Close rp_notice_preview or focus a text field. The card and selection clear. Opening rp_notice_card closes the previews for [Bell Square](BellSquare.md). Close and open rp_notice_preview alone to start from the first eligible ID. Holding any DarkRP Next shortcut hides both cards. Open rp_notice_preview across join, disconnect and chat focus, then confirm only opening it again brings a card back.
3. With Pine Steps selected, add a second asset at a distinct path with ID `pinesteps.garden`. Expect only Ash Pier. Remove the duplicate and cycle again. Remove the selected pack and expect the first remaining eligible card. Remove both and expect no card.
4. Remount and confirm current wording. Disable one reader while leaving both assets mounted and verify only the remaining reader contributes on the next update. Recreate the scene and check for stale callbacks. Verify script loading and HUD output on a clean client separately from content discovery.

### Check veto and replacement

1. Give each board its own trusted marker and exact target as described below. Verify both with `rp_read`. Register a [notice rule](Rules.md) using `Rp.Server.TryRegisterNoticeRule` with ID `qa.ash` and predicate `c => c.BoardId == "ashpier.tides"`. Expect duplicate registration to fail, Ash to return “Notice unavailable.” and Pine to stay readable. The public rp_notice_preview previews remain available. Dispose the rule and retry Ash.
2. In a disposable host fixture, change Ash text or remove Ash during the predicate and return false. Before delivery the host traces again and compares the exact hit object and the full definition, including the prompt. A changed field or missing board stops that read. Retry after a stable remount to see current text. Identical public fields at the same target can still pass, even if the resource instance changed. This comparison cannot identify the publisher or prove uninterrupted mounting.
3. In a client fixture, replace the Ash reader after submission and before FinishUpdate. Replay its old callback. Only Pine should draw until the replacement submits. Then interrupt resource enumeration by throwing after the first asset. Expect no exception to escape, no partial card and no automatic retry while rp_notice_preview stays open. Restore both assets, close rp_notice_preview and open it again to see Ash.

## Trusted map setup with Quayside

1. Mount the [Quayside pack](../../Examples/Addons/Quayside) and discover the catalog. Expect [the market notice](../../Examples/Addons/Quayside/Assets/quayside/boards/market.drnboard) under `quayside.market`.
2. In a trusted map, add **Noticeboard Marker** to a map-authored object. Assign **Target** explicitly to the exact object a host trace should hit, including when the marker lives on that object. Set **Board Id** to `quayside.market`. A parent, child, same-name object or unset target cannot substitute for that reference.
3. Supply the complete set of trusted map markers for the scene. Exclude player-created copies and client-provided references. A marker cannot establish its own provenance. Use the current validated catalog and the host's exact hit object.

```csharp
if ( !DarkRPNext.NoticeboardCatalog.TryDiscover( [], out var boards, out _ ) ||
    !DarkRPNext.NoticeboardBinding.TryResolve( scene, hitObject, trustedMarkers, boards, out var notice ) )
    return;
// notice.Prompt is "Read the market notice".
```

This lookup only returns public text. The host must independently validate the actor, range, visibility and interaction permissions. The marker installs no input, command, UI or reward.

## Ambiguity and unload checks

- Two different targets may share an ID. Two active markers in the scene pointing at one target make that target unavailable, even if their IDs match or one definition is missing. Remove or disable the extra marker and retry. Other targets remain independent.
- Disable or destroy the target, clear its reference or change the ID's case. Expect false and a default notice. Rebuild the trusted marker set when the scene changes.
- Unmount Quayside, discard cached prompts and rediscover from current mounts and registrations. With no other contributor, discovery succeeds with an empty list and lookup fails. Suspend lookup if discovery fails. A retained snapshot cannot establish that a pack is still mounted.
- Remount and rediscover. Expect the original heading **Lost and found at the night market** when exactly one active marker matches again.

Run `pwsh -NoProfile -File ServerTests/Addons/Check.ps1` from the game root. The runner compiles the registration example with the extension sources against local engine assemblies when FACEPUNCH_ENGINE is set. It simulates mounted content separately. World interaction, packaging and live loading remain unverified.
