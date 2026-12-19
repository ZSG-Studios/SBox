# Addon author quickstart

## Choose a starting point

**Optional offline inventory exercise.** Start with [Orchard Tray](Products.md#optional-food-inventory-example) if you want to practice product IDs and recovery. Use PowerShell 7 from the game root and a private temporary folder on this PC outside the checkout, installation and mount paths. Copy the manifest and two food items, check the labels, then introduce and repair a duplicate ID. This exercise needs no host, vendor, price file or upload. It covers inventory metadata only.

| Goal | Copy one example | Check it on a private dedicated host |
| --- | --- | --- |
| Publish public Workshop data | [Quayside](../../Examples/Addons/Quayside) contains one notice. Mount the pack and start a fresh scene. | Open `rp_notices` and look for **Lost and found at the night market**. No map marker is required. |
| Add a local scripted interaction | [BellSquare](../../Examples/Addons/BellSquare) pairs a notice with a public `.csx` reader. Keep both manifest entries and the matching parent game adapter. | With gameplay focused, run **rp_notice_card** (bind it to a key) to open the book swap and run it again to close it. [Reader details](BellSquare.md) |
| React to a committed server change | Compile [DirectoryRefresh.Server.cs](../../Examples/Addons/Compiled/DirectoryRefresh.Server.cs) beside a trusted caller in the same server assembly. Retain one `CityExamples.DirectoryRefresh` and check `TryAttach(scene)`. | With [Courier enabled](JobAdmission.md#built-in-host-availability), switch from Citizen to Courier through `rp_menu`. After a successful change, `TakeRefresh()` returns true once, then false. [Observer details](Events.md#job-changes-on-a-dedicated-host) |
| Use city businesses, stores, banking, permits or medical services | Read [City services](CityServices.md): a custom business type, a store catalogue, and compiled examples for permits, service charges, balances and hospital fees. | Load the JSON samples on a private host, then call each example from your own server code. |
| See or replace addon content on a server | Read [Content list and replacements](ContentList.md): `rp_addons [kind]` for staff, and `Replaces` plus the owner's approval file to replace another pack's entry on purpose. | Run `rp_addons` as staff with `drn.admin.view`; an unapproved replacement shows as a rejected catalogue. |
| Learn the API's shape and promises | Read [The Rp API](Api.md): groups, naming (Get, TryGet, GetAll, Can, Request, Register, past-tense events) and the compatibility policy. | The full entry list is in Architecture.md, "Rp entry points". |

**Trust and approval.** Assume clients can inspect every Workshop asset and script. Keep permissions, prices and approval files on the host. A package mount supplies definitions. The operator reviews and approves each feature independently. A script can request a preview without gaining permission to perform a server action. Use the [architecture and C# API index](../Architecture.md) to check which side owns a call.

**Reload and removal.** For a clean check, remove the pack and start a fresh scene. Confirm the notice disappears or rp_notice_card stops drawing. For the compiled example, call `Dispose()` on unload and create a fresh observer for the next scene. Verify that the old instance receives no further updates. Test live reload separately.

## Local pack generators

For a first two-project exercise, [generate a journal and its kiosk](Vendors.md#start-with-a-product-and-kiosk). One command creates both public projects and their local dependency file.

Use PowerShell 7.4+ on Windows. Run the relevant `New-*Pack.ps1` script from this checkout or copy it together with [Write-LocalPack.ps1](Write-LocalPack.ps1) from the same revision. Keep the two scripts side by side. The generator validates the resource and calls the private writer relative to its own location. Leave both scripts outside the generated addon.

From the game root, run `& ./Docs/Addons/<script>` with the required parameters below. Follow the example link for a complete command. Operators compare separate private files. Keep policies out of public assets.

| Script | Required parameters | Example | Offline operator check |
| --- | --- | --- | --- |
| [New-JobPack.ps1](New-JobPack.ps1) | `-Workspace` `-JobId` `-DisplayName` | [Town Archivist](JobPack.md) | [Compare-JobApprovals.ps1](../Configuration/Compare-JobApprovals.ps1) for [seat limits](../Configuration/README.md#compare-private-job-approvals-offline) |
| [New-JobAgendaPack.ps1](New-JobAgendaPack.ps1) | `-Workspace` `-JobId` `-Instructions` | [Archivist brief](JobAgendas.md#generate-an-elmbridge-companion-offline) | [Compare-JobAgendaApprovals.ps1](../Configuration/Compare-JobAgendaApprovals.ps1) for [exact wording](../Configuration/JobAgendaApprovals.md#compare-local-reviews-before-reloading) |
| [New-NoticePack.ps1](New-NoticePack.ps1) | `-Workspace` `-BoardId` `-Prompt` `-Heading` `-Message` | [Birch Walk](Noticeboards.md#generate-a-private-data-pack-offline) | [Compare text revisions manually](Noticeboards.md#rehearse-a-text-only-upgrade) |
| [New-LawTemplatePack.ps1](New-LawTemplatePack.ps1) | `-Workspace` `-TemplateId` `-SuggestedText` | [Rose Quay](LawTemplates.md#generate-a-private-charter-suggestion) | [Compare-LawTemplateApprovals.ps1](../Configuration/Compare-LawTemplateApprovals.ps1) for [wording review](../Configuration/LawTemplateApprovals.md) |
| [New-CivicProposalPack.ps1](New-CivicProposalPack.ps1) | `-Workspace` `-ProposalId` `-Question` `-Labels` | [Maple Park](CivicProposals.md#generate-a-private-proposal-offline) | [Compare-ProposalApprovals.ps1](../Configuration/Compare-ProposalApprovals.ps1) for [question and label order](../Configuration/README.md#civic-proposal-approvals) |
| [New-ProductPack.ps1](New-ProductPack.ps1) | `-Workspace` `-ProductId` `-DisplayName` `-Description` | [Purple plum](Products.md#generate-one-inventory-item-offline) | [Compare-FoodApprovals.ps1](../Configuration/Compare-FoodApprovals.ps1) for [dormant food metadata](../Configuration/FoodApprovals.md#compare-two-approval-files-offline) only |
| [New-VendorPack.ps1](New-VendorPack.ps1) | `-Workspace` `-VendorId` `-DisplayName` `-ProductIds` | [Quay Fruit Stand](Vendors.md#generate-a-vendor-companion-offline) | Review each product separately under [shop policy](../Configuration/ShopApprovals.md) |
| [New-VehiclePack.ps1](New-VehiclePack.ps1) | `-Workspace` `-VehicleId` `-DisplayName` `-Model` | [Library Cart](VehicleModels.md#generate-a-private-metadata-pack-offline) | [Compare-VehiclePrices.ps1](../Configuration/Compare-VehiclePrices.ps1) for [fleet listings](../Configuration/VehiclePrices.md#compare-local-copies-offline) |
| [New-PropertyGroupPack.ps1](New-PropertyGroupPack.ps1) | `-Workspace` `-GroupId` `-MapId` `-Title` `-DoorKeys` | [Oak Court](PropertyGroups.md#generate-a-group-offline) | [Compare-PropertyPrices.ps1](../Configuration/Compare-PropertyPrices.ps1) for [map-specific groups](../Configuration/PropertyPrices.md#compare-private-copies-offline) |

Pass `-DoorKeys` as a string array. The agenda needs an existing job with the same ID. Follow [Elmbridge](Elmbridge.md#generate-the-two-projects) to create the pair and compare each policy independently.

**Inventory.** Run [Get-PackInventory.ps1](Get-PackInventory.ps1) with `-Project` and one or more explicit addon manifest paths. See the [Elmbridge inventory and missing file example](Elmbridge.md#inventory-the-public-files). It supports the data formats above, including multiple resources listed on separate lines.

Add [`-ConflictsOnly`](Elmbridge.md#check-for-resource-conflicts) to report repeated IDs within each resource type and shared asset paths across projects.

Supply an existing, exclusive disposable workspace on a fixed local drive outside the checkout, engine and mount folders. Each successful run returns a new folder containing one manifest and one asset. The writer refuses existing destinations and cleans up its temporary files on a handled write failure. After a forced interruption, inspect any `.pack-<guid>` folder in that workspace before discarding only the incomplete run. Keep all outputs private.

**Rollback.** Keep revisions in separate workspaces and select a single version for each ID. See [job withdrawal](JobAdmission.md#compare-and-roll-back), [missing brief recovery](Elmbridge.md#catch-a-revision-and-recover-a-missing-brief), [notice rollback](Noticeboards.md#rehearse-a-text-only-upgrade), [product restoration](OrchardTray/README.md#compare-saved-lookups), [vehicle removal](../Configuration/VehiclePrices.md#refresh-and-removal) and [property rollback](../Configuration/PropertyPrices.md#apply-or-roll-back). Offline comparisons leave host state unchanged.

## Adapt a Workshop pack

Start with [Quayside](../../Examples/Addons/Quayside) for a single notice. The optional [four-project preflight](ReleaseChecklist.md#private-local-preflight) checks a fixed list of unchanged examples. It excludes Quayside and your adapted projects.

1. **Author** — Copy the folder outside the game as a separate addon project. Give it your own organization, identifier and title. Point `Metadata.ParentPackage` at the installed game package (`local.darkrp_next` in this checkout).
2. Rename the asset folder and change the manifest’s `Resources` line to match the path relative to `Assets`. In the [notice](../../Examples/Addons/Quayside/Assets/quayside/boards/market.drnboard), keep schema 1, give `BoardId` a unique lowercase `pack.board` ID and edit the three plain text fields. Keep IDs stable after release.
3. **Host operator** — Review the author and package contents, mount the addon on a private dedicated test host and start a fresh scene. For features with operator policy, approve only reviewed IDs and wording in server data. Run the applicable refresh and check the result. An ID alone cannot establish who supplied it.
4. **Tester** — Join with a clean client, open `rp_notices` and read the new heading and message. Remove the pack, start a fresh scene and verify the entry disappears. For a physical board, a trusted map author must also [bind the target](../NoticeboardInteraction.md).

### Make a local copy

From the game root in PowerShell 7, run this example if your temporary directory is outside game and mount paths. It keeps the local organization and parent, creates a fresh folder and prints the two files. Nothing is installed.

```powershell
$ErrorActionPreference = 'Stop'
$pack = Join-Path ([IO.Path]::GetTempPath()) ("canopy-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $pack | Out-Null
Copy-Item ./Examples/Addons/Quayside/* -Destination $pack -Recurse
Rename-Item "$pack/Assets/quayside" canopy
$project = Get-Content "$pack/quayside_notices.sbproj" -Raw | ConvertFrom-Json
$project.Title = 'Canopy Notices'
$project.Ident = 'canopy_notices'
$project.Resources = 'canopy/boards/market.drnboard'
$project | ConvertTo-Json | Set-Content "$pack/quayside_notices.sbproj" -Encoding utf8NoBOM
Rename-Item "$pack/quayside_notices.sbproj" canopy_notices.sbproj
$asset = Join-Path "$pack/Assets" $project.Resources
$notice = Get-Content $asset -Raw | ConvertFrom-Json
$notice.BoardId = 'canopy.market'
$notice.Prompt = 'Read the canopy notice'
$notice.Heading = 'Market moved indoors'
$notice.Message = 'Find the stalls in the east hall today.'
$notice | ConvertTo-Json | Set-Content $asset -Encoding utf8NoBOM
Get-ChildItem -LiteralPath $pack -Recurse -File | Select-Object -ExpandProperty FullName
```

Expect `canopy_notices.sbproj` and `Assets/canopy/boards/market.drnboard`. After a private mount, open `rp_notices` and look for **Market moved indoors**. Close and reopen the browser after removal to request a fresh list. No map target or script is needed.

For independent job and shop projects, adapt [Harbor](#job-content-packs) and [PaperMill](Products.md) separately. Rename the job’s `JobId` and **both** product files’ `ProductId` values as well as the asset paths. For example, use `seaport.dock_clerk`, `leafpress.notebook` and `leafpress.postcard`. The shop works without the vendor pack. The operator must use the new exact IDs in [job approvals](JobAdmission.md) and [shop prices](../Configuration/ShopApprovals.md) and refresh each independently. Withdraw the relevant approvals and refresh before removing one pack. Check the other still works.

Use the [sample release checklist](ReleaseChecklist.md) for exact manifest paths, dependency checks, live verification and teardown.

Before renaming or retiring a pack, check [versioning and removal](Versioning.md) for session jobs, saved inventory and property titles.

Authors can [check a version 1 pack dependency order offline](PackDependencies.md#check-a-local-manifest-offline). Compiled host tools can validate the same UTF-8 JSON with [TryGetPackOrder](PackDependencies.md#compiled-example). Check installed content and approvals separately.

## Canonical addon IDs

Use exactly two parts separated by one dot. Each part starts with a lowercase ASCII letter and contains 1–32 lowercase ASCII letters, digits or underscores. The whole ID has at most 65 characters. The shared `AddonMetadata.ValidId` check rejects invalid input without trimming or changing case.

| Example | Result |
| --- | --- |
| `harbor.dock_clerk`, `a1.b_2` | Valid spelling. The referenced definition must still exist where required. |
| `Harbor.clerk`, `harbor.2clerk`, `harbor._clerk` | Invalid case or first character |
| `harbor-clerk`, `harbor..clerk`, `harbor.dock.clerk` | Missing or extra separator |
| `harbor.dock-clerk` or a 33-character part | Invalid character or length |

This grammar covers addon definition IDs, job and product references, rule IDs and listener IDs. Each catalog or registry checks its own collisions. A valid spelling alone gives no approval. Map package IDs and door keys have [separate rules](PropertyGroups.md). For built-in role IDs and the host’s approved optional listing, see [job queries](JobAdmission.md#which-job-query-to-use).

## Choose an example

### Public metadata

| Pack | Author supplies | Operator or map owner supplies |
| --- | --- | --- |
| [Harbor](#job-content-packs) | Job label | [Approval and seat cap](JobAdmission.md), then `rp_jobs_refresh` |
| [Optional Harbor spawn points](JobSpawns.md) | Stable point IDs, job IDs and map poses | Supply the trusted map root and current approved job IDs |
| [Optional custody points](CustodyPoints.md) | Stable point IDs, detention or release purpose and map poses | Supply the trusted launch map root and refresh on map changes |
| [HarborAgenda](JobAgendas.md) | Optional dock clerk onboarding text | Approve Harbor separately, [review exact wording](../Configuration/JobAgendaApprovals.md), then `rp_agendas_reload` |
| [Quayside](Noticeboards.md) | Notice and prompt | Optional trusted marker for `rp_read` |
| [PaperMill](Products.md) | Notebook and postcard | [Prices and holding limits](../Configuration/shop-prices.example.json), then `rp_shop_refresh` |
| [PaperMillVendor](Vendors.md) | Canal stall label and ordered product IDs | Approve both products, check [vendor pages](../Configuration/ShopApprovals.md) and optionally [mark the stall](Vendors.md#optional-map-marker) |
| [ClockLane](PropertyGroups.md) | Door groups and map keys | [Map markers and optional prices](../PropertyInspection.md), then `rp_property_refresh` |
| [WillowQuay](CivicProposals.md) | Advisory question and choices | [Exact approval](../Configuration/proposal-approvals.example.json), then `rp_poll_open` with the ID |
| [Reedport](LawTemplates.md) | Suggested wording | [Approval and explicit enactment](../Laws.md) |
| [Millhaven](VehicleModels.md) | Model references | [Model availability and listing prices](../VehicleListings.md), then `rp_vehicles_refresh` |

### Public scripts for local previews

The author ships a board and a readable `.csx` listener. The operator reviews the script before mounting. These examples display on the local client and contain no secrets or authoritative decisions.

| Pack | Shortcut and dependency |
| --- | --- |
| [BellSquare](BellSquare.md) | rp_notice_card, fixed board and parent game adapter |
| [AshPier and PineSteps](Noticeboards.md#two-independent-readers) | rp_notice_preview, scene preview system and rp_notice_next cycling |
| [AlderYard](AlderYard.md) | rp_notice_toggle alder, optional compiled parent adapter, English board and native French localization |

### Trusted compiled source

The game maintainer reviews and integrates [these source files](../../Examples/Addons/Compiled) into a trusted build. Keep private logic in `.Server.cs`. These files have no standalone Workshop manifest. Shared source may reach clients.

| Source | Integration owner’s next step |
| --- | --- |
| [ArchiveJobs.Server.cs](#compiled-jobs) | Hold the registration, then have the operator approve the job |
| [PressJobs.Server.cs](PressJobs.md) | Load the scene registration and maintenance veto before approval |
| [PressBindery.Server.cs](PressBindery.md) | Load Press and Bindery explicitly under one scene owner, then refresh each approval separately |
| [BinderyProducts.cs](Products.md) and [BinderyBusiness.Server.cs](Bindery.md) | Use the definition once, register it and obtain host pricing |
| [BinderyPurchaseRule.Server.cs](Rules.md#purchase-veto-for-limited-stock) | Optionally veto another bookmark during a shortage |
| [BinderyMilestone.Server.cs](Events.md#confirmed-purchases) | Count the first 100 distinct confirmed bookmark receipts locally |
| [CourierCounter](CourierCounter/README.md) | Count observed courier deliveries per binding in memory and release the listener on teardown |
| [SalaryCounter](Events.md#salary-payments) | Count salary notifications privately. Delivery is staged until INT-55 activation |
| [PaperMillBrowser.Server.cs](Vendors.md#compiled-papermill-browser) | Render the canal stall from freshly approved products |
| [ProductLookup.Server.cs](Products.md#inspect-a-saved-product-id) | Compare a saved ID against approved and withdrawn catalog snapshots |
| [CustodySummary.Server.cs](Events.md#combined-custody-example) | Install a duration veto and anonymous outcome counters together |
| [CivicDirectory.Server.cs](CivicDirectory.md) | Call from a trusted view to read enacted rules |
| [StaffDirectory.Server.cs](StaffDirectory.md) | Read one current job field in an authorized private view |
| [LibraryNotices.cs](Noticeboards.md#compiled-registration) | Include once in the caller’s fresh catalog |
| [MarketNoticeRule.cs](Rules.md) | Evaluate a standalone market rule with trusted update state |
| [MarketNoticeUpdate.Server.cs](Rules.md#dedicated-map-read-veto) | Hold a scene veto during a market update in an integrated host |
| [MarketActivity.cs](Events.md) | Subscribe to an existing publisher and dispose the handle |
| [DirectoryRefresh.Server.cs](Events.md#job-changes-on-a-dedicated-host) | Request a private view refresh after committed job changes |

### Character menu and private report status

Compile [CharacterMenu.Client.cs](../../Examples/Addons/Compiled/CharacterMenu.Client.cs) into your client source build. Open it on a private, pointer-enabled panel after the local pawn and player data are ready. Keep the returned instance for the visit.

```csharp
// Inside the client menu owner
private CityExamples.CharacterMenu names;

public bool OpenNames( Sandbox.UI.Panel parent )
{
	if ( names != null ) return false;
	return CityExamples.CharacterMenu.TryAttach( parent, out names );
}

public void CloseNames()
{
	names?.Detach();
	names = null;
}
```

Call `CloseNames()` when leaving the page, changing pawn or session, or unloading the addon. Attach again on the next explicit visit. Each visit owns the local `canal.residents` contribution. An existing registration or a duplicate menu prevents attachment. The [picker](../../Code/Roleplay/Api/CharacterNames.cs) merges starter names and registered suggestions. If its contents change, the next click refreshes the choices and asks the player to choose again. Detach before replacing a source with identical text because snapshots expose spelling, not provider identity.

- **Next suggestion** keeps the typed draft. **Copy suggestion to draft** replaces it locally. **Check suggestion**, **Check draft** and **Check name rules** use [private reads](../../Code/Roleplay/Api/SocialActions.CharacterNames.cs). Availability reserves nothing.
- **Review name** previews the exact draft locally. Only **Submit** requests a rename. **Review clearing my name** requires its own **Confirm clear**. Both [host requests](../../Code/Roleplay/Core/Shared/GameManager.CharacterNameRules.cs) use the current language and share the host’s rename cooldown. Wait for the private reply before showing success.
- **Cancel**, edits, suggestion changes and switching between English and French retire the confirmation. The draft survives cancellation and language changes. Opening the menu and pressing Enter never submit.
- **Refresh tints** compares the applied tint with this session’s favorite, including strength. **Check tint eligibility ** requests a private host reply. **Preview favorite** opens Character with that tint picked, only if the displayed pair still matches. If unavailable, choose **Open appearance editor** separately (it opens Character too). Only the Appearance card’s explicit **Apply** requests a tint change. Refresh after returning to read the synchronized result.
- For a full-strength favorite, choose **Preview light alternative** to see the same hue at half strength. This leaves the favorite intact. If the favorite or applied tint changed before the click, the menu refreshes without opening a preview. Choose again from the updated controls.
- **My report status** [reads only the caller’s status](../../Code/Roleplay/Api/ReportActions.cs) and leaves the draft intact. The host may disable this read. It neither submits a report nor opens staff review.

### Native action, whisper and yell help

Call `WhisperHelp.AddButtons` once per fresh client menu and pass a local text display as `showHelp`. Each channel’s help button displays instructions locally. Only the distance button [requests chat distances](../../Code/Roleplay/Api/SocialActions.Chat.cs) in a private host reply.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class WhisperHelp
{
	public static void AddAsideButtons( Action<string, Action> addButton, bool french )
	{
		addButton( french ? "Guide des apartés" : "Open aside guide", CityGuide.OpenAsideHelp );
		addButton( french ? "Vérifier la réception" : "Check aside reception",
			() => SocialActions.RequestAsideReception( french ) );
		addButton( french ? "Accepter les apartés" : "Allow asides",
			() => SocialActions.SetAsideReception( true, french ) );
		addButton( french ? "Refuser les apartés" : "Stop receiving asides",
			() => SocialActions.SetAsideReception( false, french ) );
	}

	public static void AddButtons( Action<string, Action> addButton, Action<string> showHelp, bool french )
	{
		addButton( french ? "Décrire une action" : "Describe an action", () => showHelp( french
			? "Si activé, tapez /me ouvre son carnet dans le chat normal."
			: "When enabled, type /me opens a notebook in normal chat." ) );
		addButton( french ? "Décrire la scène" : "Describe the scene", () => showHelp( french
			? "Si le serveur les propose, tapez /emotefr city.rain ou /emotefr city.bell dans le chat normal. Si /do est activé, rédigez votre propre description après /do."
			: "If listed, type /emote city.rain or /emote city.bell in normal chat. If /do is enabled, write your own description after /do." ) );
		addButton( french ? "Comment chuchoter" : "How to whisper", () => showHelp( french
			? "Dans le chat normal, tapez /whisper suivi d’un espace et de votre message. Les joueurs proches peuvent le lire."
			: "In normal chat, type /whisper followed by a space and your message. Nearby players can read it." ) );
		addButton( french ? "Comment crier" : "How to yell", () => showHelp( french
			? "Si le serveur le permet, tapez /yell suivi de votre message dans le chat normal. Le cri porte plus loin et a son propre délai."
			: "When enabled, type /yell followed by your message in normal chat. A yell reaches farther and has its own cooldown." ) );
		addButton( french ? "Guide de discussion" : "Open chat guide", CityGuide.OpenChatHelp );
		addButton( french ? "Guide du chuchotement" : "Open whisper guide", CityGuide.OpenWhisperHelp );
		addButton( french ? "Guide du chat d’équipe" : "Open team chat guide", CityGuide.OpenTeamChatHelp );
		addButton( french ? "Portées du chat" : "Show chat distances",
			() => SocialActions.RequestChatRanges( french ) );
	}
}
#endif
```

**Open chat guide** and **Open whisper guide** use [CityGuide](../../Code/Roleplay/Api/CityGuide.cs) to open the M menu on Help (see [Opening menu pages](#opening-menu-pages)). Both leave an open menu or screen alone. Click **Show chat distances** separately. When yelling is enabled, the private reply includes the `/yell` range and cooldown. The extra wait between yells applies alongside the ordinary chat cooldown.

To reach a wider audience when enabled, type `/yell The market is open` in normal chat. Ordinary messages still use the normal proximity range.

When enabled, type `/me opens a notebook` for a custom action or `/whisper The meeting is upstairs` for nearby speech. Use `/emote` followed by an approved ID for a predefined action. The player enters and sends each message manually in normal chat. A whisper can reach multiple nearby players. Treat it as public within that range. None of these buttons sends chat, changes the draft or lists listeners.

### Nearby scene prompts

In a private copy of the [starter emote menu](../Configuration/emote-menu.example.json), merge these two entries into `Choices` alongside `city.greet` and `city.thanks`. The operator reviews the combined menu for `darkrp/emote-menu.json`. The addon cannot enable it.

```json
{
  "city.rain": {
    "Label": "Rain on the awning",
    "Action": "imagines rain tapping on the market awning.",
    "FrenchLabel": "Pluie sur l’auvent",
    "FrenchAction": "imagine la pluie qui tambourine sur l’auvent du marché."
  },
  "city.bell": {
    "Label": "A distant bell",
    "Action": "describes a faint bell echoing across the quay.",
    "FrenchLabel": "Une cloche au loin",
    "FrenchAction": "décrit le son lointain d’une cloche qui résonne sur le quai."
  }
}
```

Click **Describe the scene** for local instructions. To share a preset with nearby players, manually enter `/emote city.rain` or `/emotefr city.rain` in normal chat. The host supplies the approved wording. The separately enabled `/do` command takes the player's own text, for example `/do A paper boat drifts by.` or `/do Un bateau en papier passe.` Both forms are roleplay suggestions. They change no weather, sounds or game state and establish no facts about other players.

### Check team chat reach

Click **Open team chat guide** to focus the range control without making a request. Click **Show chat distances** separately to ask the host for the current rules. Look for `/team` in the private reply. A job-wide setting covers players with the same current job. A positive distance also requires them to be within that range. If the reply omits `/team`, treat its reach as unknown. The reply gives no recipient list. Sending a message still requires typing it in native chat.

### Choose whether to receive asides

**Open aside guide** focuses the status button when the guide is idle. Opening help leaves existing drafts alone and sends no request. If the host sets a time limit, **Check aside reception** reports the remaining time without extending it. After expiry, click **Allow asides** again only if you want to resume receiving them. Never schedule a renewal.

Call `WhisperHelp.AddAsideButtons( addButton, french )` once per fresh menu. These [session controls](../../Code/Roleplay/Api/SocialActions.Asides.cs) start with reception off on a new connection. **Check aside reception** only asks for your current setting. Click **Allow asides** or **Stop receiving asides** separately and wait for the host reply. Never restore a previous opt-in automatically.

The operator must enable `AllowAsides`. A sender manually enters `/aside <SteamID64> <text>` in native chat using the exact ID of one nearby player who opted in. The message can appear in native chat history. No sample button sends text, looks up a recipient or lists other players’ preferences.

### Welcome desk postcards

On a fresh menu, call `AddPostcards` for the mailbox, `AddStatus` for your settings and `AddComposer` to write a card. Each opens its own control in Jobs only when the guide is idle. No shortcut reads a card, changes consent, fills in a recipient or sends anything.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class WelcomeDesk
{
	public static void AddPostcards( Action<string, Action> addButton, bool french ) =>
		addButton( french ? "Ouvrir les cartes postales" : "Open postcards", CityGuide.OpenPostcards );

	public static void AddStatus( Action<string, Action> addButton, bool french ) =>
		addButton( french ? "État des cartes postales" : "Postcard status", CityGuide.OpenPostcardStatus );

	public static void AddComposer( Action<string, Action> addButton, bool french ) =>
		addButton( french ? "Écrire une carte postale" : "Compose postcard", CityGuide.OpenPostcardComposer );
}
#endif
```

**Postcard status** and **Compose postcard** open the M menu on Help. The menu has no postcard controls yet: until it does, players use the `rp cards …` console commands. No request is sent by either button.

**English** — When the host enables postcards, reception starts off. Turn it on to accept one card. Read privately on demand, clear the card to make room, or turn reception off to clear it and stop receiving. Senders choose a fixed template (`welcome`, `thanks` or `meet`). Cards expire after the host’s time limit or when either player leaves. Reconnecting starts a new session.

**Français** — Si le serveur propose les cartes postales, la réception est désactivée au départ. Activez-la pour accepter une carte. Lisez-la en privé, effacez-la pour libérer la place ou désactivez la réception pour effacer la carte et ne plus en recevoir. L’expéditeur choisit un modèle prédéfini (`welcome`, `thanks` ou `meet`). La carte expire après le délai fixé par le serveur ou dès que l’un des deux joueurs quitte la session. La reconnexion ouvre une nouvelle session.

## Opening menu pages

`CityGuide.Open*` and `CityGuide.TryOpen*` keep their signatures. Each opens the M menu from idle on a page of its rail (never an old guide body) and sends no request. They do nothing while another menu, report form or text field is open. The `TryOpen*` methods return true when the menu began opening.

| Method | Page |
|---|---|
| `OpenJobs`, `OpenCourier` | Jobs |
| `OpenShop`, `TryOpenShopProduct` | Shop (`TryOpenShopProduct` selects that product once the catalogue loads; it never quotes or buys) |
| `OpenProperty` | Property |
| `OpenVoting`, `OpenLaws` | City |
| `TryOpenPaymentRecipient` | Payments, with that player selected |
| `OpenInventory`, `OpenNeeds`, `OpenFoodPicker`, `OpenRest`, `OpenRestBenefitHelp`, `OpenClinicHelp`, `OpenClinicDirectory`, `TryOpenCollection`, `TryOpenCollectionSources` | Inventory |
| `OpenChatHelp`, `OpenWhisperHelp`, `OpenAsideHelp`, `OpenTeamChatHelp`, `OpenActivityHelp`, `OpenPostcards`, `OpenPostcardStatus`, `OpenPostcardComposer` | Help |

`OpenNotices` opens City › Notices. `AppearancePresets.TryOpenEditor` opens Character (its Appearance card). `TryPreview( id )` does the same with that tint picked once the permitted list arrives; the model is not previewed, and nothing changes until the player presses Apply.

## Job content packs

To start in an empty private folder, [generate the Town Archivist pack](JobPack.md). For the complete offline exercise, [create the job and companion, then compare admission and wording separately](Elmbridge.md).

Copy `Examples/Addons/Harbor` outside the game as a separate addon project. Give the project a unique title, organization and identifier. Keep `Metadata.ParentPackage` set to `local.darkrp_next` for development. For a release, match the actual game package ID. Rename the asset folder to your pack namespace and update `Resources` relative to `Assets` so packs use distinct paths.

Each `.drnjob` contains public metadata only.

```json
{
  "SchemaVersion": 1,
  "JobId": "harbor.dock_clerk",
  "DisplayName": "Dock Clerk"
}
```

Keep the ID stable across renames. Both parts match `[a-z][a-z0-9_]{0,31}` with a single dot between them. Display names use 1–48 UTF-16 units with no leading or trailing whitespace, control characters or angle brackets. Server policy owns availability, permissions, interactions and rewards.

## Compiled jobs

Compile [ArchiveJobs.Server.cs](../../Examples/Addons/Compiled/ArchiveJobs.Server.cs) with a trusted server module. Keep the file outside Workshop content. The example contributes the public label **Archive Sorter** under `archive.sorter`. It does not make a job selectable or change anyone's role or pay.

On the dedicated game thread, keep one `CityExamples.ArchiveJobs` instance for the lifetime of the module. Call `TryLoad(out var error)` after mounts are ready. The example uses this SDK call internally.

```csharp
var job = new DarkRPNext.AddonJob( "archive.sorter", "Archive Sorter" );
if ( !DarkRPNext.Api.Rp.Server.TryRegisterJob( job, out var handle, out var error ) )
{
    Log.Warning( error );
    return;
}
// Store handle on the module and dispose it at unload.
```

Use the example or the direct call once per ID. Registration validates the combined candidate, including mounted resources and other staged jobs. It rejects invalid metadata, duplicate IDs and the reserved IDs `drn.citizen` and `drn.courier`. Failure returns a null handle and leaves earlier entries intact. Keep a successful handle across frames. Do not overwrite it with the result of a second attempt.

Dispose the module or its handle on unload, before registering the same ID again. Repeated disposal is safe, including after a replacement registers. Registrations are local to the server process. They do not expire automatically at scene changes.

## Host publication

Registration and disposal affect the next metadata discovery. Disposing a compiled registration immediately closes its approval even if the old name still appears in a snapshot. A replacement needs a successful refresh before it can accept applications. Dedicated startup performs the initial refresh. The host runs `rp_jobs_refresh` after later changes. With Harbor and ArchiveJobs loaded, expect `archive.sorter` then `harbor.dock_clerk` in the metadata. Follow the [job admission and unload guide](JobAdmission.md) and [two-job unload check](PressJobs.md#check-an-independent-job-during-unload).

`AddonJobCatalog.Current` starts empty. On the dedicated game thread a successful refresh publishes the scene’s operator approvals and immutable metadata in ordinal ID order together. The built-in IDs `drn.citizen` and `drn.courier` are reserved. On discovery or approval failure the previous pair remains in effect for that scene. Correct the pack or policy and retry. Reads never trigger discovery. The process-local metadata does not replicate to clients.

For previews, `TryDiscover(existingJobIds, out var jobs, out var error)` reads mounted resources plus staged jobs in server builds. `TryBuild(resources, existingJobIds, out jobs, out error)` validates only the explicit resources. Both leave `Current` untouched. Pass all reserved IDs to these lower-level methods. Duplicate and reserved IDs compare case-insensitively. Validation failure returns an empty candidate with an error.

Run `pwsh -NoProfile -File ServerTests/Addons/Check.ps1` from the game root for the shared catalog checks. With PowerShell 7.7 and FACEPUNCH_ENGINE set, this also compiles against local engine assemblies. Discovery tests substitute an in-memory resource library. Verify the server-only registration path separately with the example and host refresh sequence above. Live hotload and packaged Workshop loading still require dedicated and clean-client checks.
