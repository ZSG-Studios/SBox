# Civic proposals

The [Willow Quay pack](../../Examples/Addons/WillowQuay/) describes a non-binding poll about a riverside path. Mounting the pack provides public wording only. It cannot start a vote, choose eligible voters, spend money or trigger a city change.

## Author a proposal

Copy the sample into a separate content project. Set a unique project identity and match `Metadata.ParentPackage` to the game build. The sample targets `local.darkrp_next`. List the asset path relative to `Assets` in the project’s `Resources` field. Use a distinct path and namespace for each pack.

Each `.drnpoll` file contains three fields.

```json
{
  "ProposalId": "willowquay.riverside",
  "Question": "Which improvement would you prefer for the riverside path at Willow Quay? (Non-binding poll)",
  "Labels": [
    "Shaded benches",
    "A drinking fountain",
    "More bike racks",
    "Keep the path as it is"
  ]
}
```

- **ProposalId** consists of two parts separated by one dot. Each part matches `[a-z][a-z0-9_]{0,31}`. The ID identifies the proposal, never an individual ballot.
- **Question** is a single line of 1–160 UTF-16 units.
- **Labels** contains 2–6 choices of 1–48 UTF-16 units each. Author order is preserved. Labels must be unique within the proposal under ordinal case-insensitive comparison. For example, `Benches` and `BENCHES` conflict.

Use NFC-normalized plain text. Use single ordinary spaces between words. Leading, trailing and repeated spaces, other whitespace, control and format characters, malformed UTF-16 and angle brackets are rejected. Keep labels visually distinct. Review visually similar characters manually.

## Generate a private proposal offline

Use PowerShell 7.4+ on Windows from the game root. Keep [New-CivicProposalPack.ps1](New-CivicProposalPack.ps1) beside [Write-LocalPack.ps1](Write-LocalPack.ps1). Follow the [workspace requirements](README.md#local-pack-generators) and check that the temporary directory is private and outside game, installation and mount folders on this PC.

```powershell
$ErrorActionPreference = 'Stop'
$workspace = Join-Path ([IO.Path]::GetTempPath()) ("poll-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace | Out-Null
$fields = @{
    Workspace = $workspace
    ProposalId = 'maplepark.green'
    Question = 'Which addition would you prefer at Maple Park? (Non-binding poll)'
    Labels = @('Shaded seats', 'Bike racks', 'No change')
}
$folder = & ./Docs/Addons/New-CivicProposalPack.ps1 @fields
$manifest = Get-Content -LiteralPath "$folder/maplepark_poll.sbproj" -Raw | ConvertFrom-Json
if ($manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $manifest.Resources -cne 'maplepark/polls/green.drnpoll') { throw 'Check the manifest' }
$asset = Join-Path "$folder/Assets" $manifest.Resources
$proposal = Get-Content -LiteralPath $asset -Raw | ConvertFrom-Json
if ($proposal.ProposalId -cne $fields.ProposalId -or $proposal.Question -cne $fields.Question -or
    (Compare-Object $fields.Labels $proposal.Labels -CaseSensitive -SyncWindow 0)) { throw 'Check the proposal' }
$empty = './Docs/Configuration/proposal-approvals.empty.json'
& ./Docs/Configuration/Compare-ProposalApprovals.ps1 -Before $empty -Candidate $empty -Proposals @($asset)
```

Expect `Unreviewed` for `maplepark.green`. The comparison uses [PolicyReaders.Private.ps1](../Configuration/PolicyReaders.Private.ps1) in the configuration folder. Keep both operator scripts and all reviews outside the generated `local.maplepark_poll` project. Only its manifest and one public asset belong there.

Use fresh workspaces for revisions. Reusing the destination fails. Supplying `Bike racks` and `BIKE RACKS` together also fails. Reordering distinct choices preserves the ID but changes the wording under [operator review](../Configuration/README.md#civic-proposal-approvals). The exercise opens no ballot. Discard the private workspace after checking it.

## Discovery and conflicts

Call `DarkRPNext.CivicProposalCatalog.TryDiscover(out var proposals, out var error)` after mounts finish. For explicit inputs call `TryBuild(resources, out proposals, out error)`. Success returns a read-only snapshot in ordinal proposal ID order. The labels are copied from the assets. An empty set succeeds with no proposals.

A missing collection, invalid entry or duplicate ID returns false, an empty list and a diagnostic. Two packs declaring the same ID conflict even when their wording matches. Neither takes precedence. Remove the duplicate or assign a new namespaced ID, then rebuild and review the complete candidate. Never use a partial result or silently substitute a similarly named proposal.

## Server approval boundary

The dedicated host checks the [approved question and ordered choices](../Configuration/proposal-approvals.example.json) against current mounts when opening a poll. With Characters and Voting enabled, a ready voter and a free ballot slot, run `rp_poll_open willowquay.riverside` on the host. Players can inspect the ballot with `rp_ballot`. See [operator setup](../Configuration/README.md).

1. Verify the trusted package source, proposal ID, exact question and ordered labels. Leave unknown or changed content inactive until reviewed. An ID alone cannot authenticate a pack.
2. Open a ballot only through an approved server action. Create a fresh ballot ID, freeze the approved wording and option order, and let the server decide eligibility, timing, quorum and outcomes. Do not remap votes to a refreshed label list.
3. Render strings as plain text. Never interpret labels as commands, scripts, callback names, permissions or rewards. A winning choice in the Willow Quay poll is advisory only.
4. After removal or validation failure, prevent new ballots from using unavailable content. Keep any already-open ballot tied to its original snapshot or close it through server policy.

## Read from a client menu

Compile this example in the client, separately from the Willow Quay data pack. Call `AddButtons` once per fresh menu. Bind each supplied action to a click. Building the menu sends nothing.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class PollMenu
{
	public static void AddReminderButtons( Action<string, Action> addButton, Func<bool> isFrench )
	{
		addButton( "Check poll reminder", () => CivicActions.RequestPollReminder( isFrench() ) );
		addButton( "Remind me", () => CivicActions.SetPollReminder( true, isFrench() ) );
		addButton( "Cancel reminder", () => CivicActions.SetPollReminder( false, isFrench() ) );
	}

	public static void AddRecentButtons( Action<string, Action> addButton, Func<bool> isFrench )
	{
		for ( int index = 1; index <= 5; index++ )
		{
			int position = index;
			addButton( position == 1 ? "Newest poll" : $"Older poll · {position}",
				() => CivicActions.TryReadRecentPoll( position, isFrench() ) );
		}
	}

	public static void AddTurnoutButton( Action<string, Action> addButton, Func<bool> isFrench )
	{
		addButton( "Check turnout", () => CivicActions.RequestPollTurnout( isFrench() ) );
	}

	public static void AddPetitionButtons( Action<string, Action> addButton, Func<bool> isFrench )
	{
		const string id = "willowquay.riverside";
		addButton( "Read Willow Quay petition", () => CivicActions.TryReadPetition( id, isFrench() ) );
		addButton( "Support Willow Quay", () => CivicActions.TrySupportPetition( id, isFrench() ) );
		addButton( "Check my support", () => CivicActions.RequestMyPetition( isFrench() ) );
		addButton( "Withdraw my current support", () => CivicActions.WithdrawPetition( isFrench() ) );
	}

	public static void AddButtons( Action<string, Action> addButton )
	{
		addButton( "Approved proposals", () => CivicActions.TryBrowseProposals( 1, french: false ) );
		addButton( "Propositions approuvées", () => CivicActions.TryBrowseProposals( 1, french: true ) );
		addButton( "Current ballot", CivicActions.RequestCurrentPoll );
		addButton( "Latest advisory result", CivicActions.RequestPollResult );
		addButton( "Election status", CivicActions.RequestElectionStatus );
	}
}
#endif
```

Click **Approved proposals** or **Propositions approuvées** for page one. The [directory request](../../Code/Roleplay/Api/CivicActions.Proposals.cs) accepts pages 1–9999. It never opens a poll or casts a vote.

The host’s [example settings](../Configuration/settings.example.json) leave `ShowProposalDirectory` off. For a private check, enable it in the operator settings and verify that the mounted Willow Quay question and ordered choices match the approval file. Check the private F6 reply for the riverside question before opening any ballot.

An approved proposal may have no active ballot. Use **Current ballot** separately to check what is open before deciding whether to vote.

Call `PollMenu.AddTurnoutButton( addButton, () => french )` once per menu visit. During an active advisory poll, click **Check turnout** for a single [participation request](../../Code/Roleplay/Api/CivicActions.Turnout.cs) in the current language. The operator can enable `ShowTurnout` independently of reminders. This read reports aggregate participation without voter identities or choices. Never refresh on a timer or subscribe to reminders automatically.

After the poll closes, click **Latest advisory result** separately for the retained outcome. Neither button triggers the other.

The current ballot request sends no choice. Election status reports progress without changing your nomination. Check private replies after each click.

Keep `CivicActions.RequestNominationWithdrawal()` separate from these reads. Call it only after the player explicitly confirms withdrawal. It affects only the caller’s own nomination while nominations are open. Never call it when opening the menu or reading status.

For [recent advisory results](../../Code/Roleplay/Api/CivicActions.Recent.cs), call `PollMenu.AddRecentButtons( addButton, () => french )` once. Click **Newest poll** for position 1 or **Older poll · 2** for the second most recent retained result. Each click requests a single position in the current language. The [Willow Quay preset](../Configuration/Presets/willow-quay/ballot-reminder.json) sets `RecentResultsLimit` to 3. The host may have fewer results available. Positions can shift as polls close or results expire. Check the question in each reply. Leave any active ballot alone and never request another position automatically.

## Request a reminder for the current poll

Call `PollMenu.AddReminderButtons( addButton, () => french )` once per menu visit. The [reminder requests](../../Code/Roleplay/Api/CivicActions.Reminders.cs) use English when `french` is false and French when true. Opening the menu or changing language sends nothing.

The [operator policy](../Configuration/ballot-reminder.schema.json) defaults to reminders off. When enabled, the host can send one private reminder before the current advisory poll closes.

Click **Check poll reminder** to read your status. Only **Remind me** requests a reminder for the current advisory poll. Wait for the private reply before showing it as enabled. **Cancel reminder** requests opt-out separately. These buttons never open a ballot, cast a vote or change petition support. Never subscribe again automatically after reconnect or when a new poll opens.

## Review an advisory petition

For [petition controls](../../Code/Roleplay/Api/CivicActions.Petitions.cs), call `PollMenu.AddPetitionButtons( addButton, () => french )` once per menu visit. Each click uses the current language. The host must enable the proposal directory and set `ProposalSupportTarget` to 2–64. Zero disables petition progress.

1. Click **Read Willow Quay petition**. Review the private question, choices and support count. Reading the proposal directory alone does not satisfy this step.
2. Only if you agree, click **Support Willow Quay**. This can replace your previous support in the session. Check the host reply. If the wording or settings changed, read again before deciding. Never retry support automatically.
3. Click **Check my support** and wait for the private reply. Verify the current proposal ID before deciding whether to withdraw.
4. To remove your current support, click **Withdraw my current support** separately. This applies to whichever proposal you support, even if another proposal is on screen. The request takes no ID. Never chain withdrawal to the check or retry it automatically.

The SDK checks the exact proposal ID locally. Only the host can confirm a matching read and accept support. Reaching the target never opens a poll or casts a vote. Detach callbacks when closing the menu and never restore support on reconnect.

## Verification

With only Willow Quay mounted, expect one proposal with four labels, starting with **Shaded benches**. Duplicate the ID at a second asset path or change two labels to differ only in case. Each change must reject the entire candidate. Restore the original and confirm discovery succeeds again. Confirm that mounting alone starts no vote and produces no gameplay action.

The sample has been checked with simulated discovery. Dedicated approval, live Workshop loading, vote presentation and end-to-end gameplay remain separate integration checks.
