# Proofreader job and maintenance veto

[PressJobs.Server.cs](../../Examples/Addons/Compiled/PressJobs.Server.cs) registers the optional job `press.proofreader` and a scene-local rule named `press.maintenance`. The operator controls the number of seats. The rule can only block new applications for this job. It reads the presence of a server-side maintenance file at application time.

## Install on a private dedicated test host

1. Compile the example once with the parent game's trusted server code. Keep the `.Server.cs` suffix. It is a scene system, so no map component or Workshop script is required. Do not also mount a definition with the same job ID.
2. Enable Characters and Jobs. Start with the Proofreader entry absent from the approval file and no `darkrp/press-closed.txt` under `FileSystem.Data`. Keep unrelated rules intact.
3. After the gameplay scene starts, check the server log for “Proofreader and press maintenance rule registered.” If registration fails, leave the job unapproved. A duplicate metadata ID does not replace another module. A failed veto registration releases the new metadata handle.
4. Merge the [one-seat example](press-job-approvals.example.json) into `FileSystem.Data` at `darkrp/job-approvals.json`. This is the complete file for a test host with no other optional roles.

```json
{
  "press.proofreader": { "MaxOccupants": 1 }
}
```

5. Run `rp_jobs_refresh` from the host after registration and mounts finish. Verify a successful refresh. Startup callback order can put initial discovery before registration, so repeat this check after a scene restart. A failed refresh retains the last snapshots. Only the original live registration can use that compiled job approval.

## Browse from a client menu

Compile this example separately from the server registration. Create one `PressJobMenu` per visit and language. Call `AddButtons` once with your menu button builder, dynamic row cleanup and literal-text row builder. Supply a modal `review` that displays the literal question and binds its two callbacks to separate Confirm and Cancel clicks. Dismiss the modal before invoking either callback. Treat dismissal as Cancel. Dispose the menu and remove its controls before closing or changing language. Building the menu sends no requests.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public sealed class PressJobMenu : IDisposable
{
	private JobActions.ChoicePage current;
	private string selected;
	private object pendingReview;
	private bool closed;

	public void AddButtons( Action<string, Action> addButton, Action clearRows,
		Action<string, Action> addRow, bool french, Action<string, Action, Action> review )
	{
		void Reset()
		{
			if ( closed ) return;
			pendingReview = null;
			current?.Dispose();
			current = null;
			selected = null;
			clearRows();
		}
		void Browse( int page, bool openingsOnly )
		{
			if ( closed || page is < 1 or > 9999 ) return;
			Reset();
			if ( closed || current != null ) return;
			if ( openingsOnly ) JobActions.TryRequestOpenChoices( page, french, Show, out current );
			else JobActions.TryRequestChoices( page, french, Show, out current );
		}
		void Show( JobActions.ChoicePage result )
		{
			if ( closed || current != result ) return;
			foreach ( var row in result.Rows )
				addRow( $"{row.Label} ({row.Id})", () =>
				{
					if ( !closed && current == result && result.TrySelect( row.Id, out var choice ) )
					{
						pendingReview = null;
						selected = choice.Id;
					}
				} );
			if ( result.Page > 1 )
				addRow( "Previous", () => { if ( current == result ) Browse( result.Page - 1, result.OpeningsOnly ); } );
			if ( result.Rows.Count == 3 && result.Page < 9999 )
				addRow( "Next", () => { if ( current == result ) Browse( result.Page + 1, result.OpeningsOnly ); } );
			void Read( string title, Action<string> request )
			{
				addRow( title, () =>
				{
					if ( !closed && current == result && pendingReview == null
						&& result.TrySelect( selected, out var choice ) ) request( choice.Id );
				} );
			}
			Read( french ? "Lire la fiche du poste" : "Read selected brief",
				id => JobActions.TryRequestBrief( id, french ) );
			Read( french ? "Voir mon délai de retour à ce poste (F6)" : "Check my return delay for this job (F6)",
				id => JobActions.TryRequestMyJobRejoin( id, french ) );
			Read( french ? "Options d’alerte du poste" : "Selected alert options",
				id => JobActions.TryRequestWatchOptions( id, french ) );
			Read( french ? "Consulter mon alerte" : "Check my opening alert",
				_ => JobActions.RequestOpeningWatch( french ) );

			void Review( Func<string, string> question, Action<string> send )
			{
				if ( closed || current != result || pendingReview != null
					|| !result.TrySelect( selected, out var choice ) ) return;
				var ticket = pendingReview = new object();
				void Finish( bool confirm )
				{
					if ( pendingReview != ticket ) return;
					pendingReview = null;
					if ( !confirm || closed || current != result || selected != choice.Id
						|| !result.TrySelect( choice.Id, out var exact ) ) return;
					send( exact.Id );
				}
				var job = $"{choice.Label} ({choice.Id})";
				review( question( job ), () => Finish( true ), () => Finish( false ) );
			}
			addRow( french ? "Vérifier la candidature" : "Review application", () =>
				Review( job => french ? $"Postuler pour {job} ?" : $"Apply for {job}?",
					id => JobActions.TryApply( id, french ) ) );
			addRow( french ? "Alerte par défaut" : "Watch selected (host default)", () =>
				Review( job => french ? $"Suivre {job} pour la durée par défaut et remplacer toute alerte en cours ?"
					: $"Watch {job} for the default duration and replace any current alert?",
					id => JobActions.TryWatchOpening( id, french ) ) );
			void OfferDuration( int seconds )
			{
				addRow( french ? $"Alerte de {seconds} secondes" : $"Watch selected for {seconds} seconds", () =>
					Review( job => french ? $"Suivre {job} pendant {seconds} secondes et remplacer toute alerte en cours ?"
						: $"Watch {job} for {seconds} seconds and replace any current alert?",
						id => JobActions.TryWatchFor( id, seconds, french ) ) );
			}
			OfferDuration( 60 );
			OfferDuration( 300 );
			addRow( french ? "Arrêter mon alerte" : "Stop my opening alert", () =>
				Review( _ => french ? "Arrêter mon alerte en cours, même pour un autre poste ?"
					: "Stop my current alert, even if it is for another job?",
					_ => JobActions.CancelOpeningWatch( french ) ) );
		}
		addButton( "Browse approved jobs", () => Browse( 1, false ) );
		addButton( "Browse openings only", () => Browse( 1, true ) );
		addButton( "Reset browser", Reset );
		addButton( "Jobs guide", CityGuide.OpenJobs );
		addButton( "Optional jobs", () => JobActions.TryRequestPage( 1 ) );
		addButton( "Open seats", () => JobActions.TryRequestOpenings( 1 ) );
		addButton( "Proofreader details (English)", () => JobActions.TryRequestBrief( "press.proofreader", french: false ) );
		addButton( "Proofreader details (French)", () => JobActions.TryRequestBrief( "press.proofreader", french: true ) );
		addButton( "Check job cooldown", JobActions.RequestSwitchWait );
		addButton( "My current agenda (English)", () => JobActions.ReadLocalizedJobAgenda( french: false ) );
		addButton( "My current agenda (French)", () => JobActions.ReadLocalizedJobAgenda( french: true ) );
	}

	public void Dispose()
	{
		closed = true;
		pendingReview = null;
		current?.Dispose();
		current = null;
		selected = null;
	}
}
#endif
```

Leave at least 0.25 seconds between reads. Faster clicks can receive no reply. Follow each list’s own page numbers. With the single seat occupied, the ordinary list shows Proofreader at 1/1 and the openings list omits it. A free seat can still appear during maintenance because the veto runs on application. Neither list reserves a seat.

**My current agenda** reads the player’s current role without sending the browsed job ID. For example, a Harbor dock clerk browsing Proofreader can read the clerk’s instructions in either language. Follow the [agenda setup](JobAgendas.md) with the [bilingual Harbor approval](../Configuration/job-agenda-approvals.bilingual.example.json). The reviewed English `Instructions` must still match the mounted source exactly. Missing `FrenchInstructions` falls back to that English text. PressJobs alone supplies no agenda. Existing `JobActions.ReadJobAgenda()` requests English.

Choose **Browse approved jobs** and select a row by its exact ID. Selection alone sends nothing. **Read selected brief** requests details in the menu language. **Selected alert options** requests the default duration, maximum custom duration or disabled status for that ID. Neither read changes an alert or its deadline.

Choose **Check my return delay for this job (F6)** to read your remaining wait for the selected ID in the private reply. The check leaves your manual draft and current role unchanged. A cleared delay does not guarantee an opening or admission.

Options, default and timed watches, status and stop use the menu language for private replies. An accepted watch remembers the language used to start it. Checking status in another language leaves the opening notice in the original language. The original overloads, including `TryWatchFor(id, seconds)`, keep the existing English commands.

For a full job, choose **Watch selected (host default)** to use the host’s `WatchSeconds`, or pick **60** or **300 seconds**. Each button opens a review showing the exact job and duration. Confirm only if you want to replace any current optional-job alert. To change the duration, cancel and choose again. Only Confirm sends a request. The local range is 1–3600 whole seconds. The host can disable alerts or set a lower `MaxWatchSeconds`. A request for a job that already has an opening leaves the current watch alone.

Wait for the private reply. A `true` return means local validation passed. Only an accepted watch replaces the previous one. The alert runs once in this session and reserves no seat. Closing this menu retires its callbacks and leaves the host alert alone.

With a current row selected, use **Check my opening alert** before **Stop my opening alert**. The row guards the menu visit. Stop targets whichever optional job alert is active when the host processes the request, even for a different job. Canceling the prompt sends nothing. Selecting another row or resetting the browser invalidates the old prompt. If the openings page is empty, browse the full list to select a row.

After approving `press.proofreader`, the operator can merge this entry into `FileSystem.Data` at `darkrp/job-briefs.json`. Keep other approved entries and leave this file outside the addon.

```json
{
  "press.proofreader": {
    "English": "Check spelling and punctuation before the paper goes to print.",
    "French": "Vérifiez l’orthographe et la ponctuation avant l’impression du journal.",
    "SuggestedTint": 12,
    "PickerLabel": "Proofreader",
    "FrenchPickerLabel": "Correcteur"
  }
}
```

Click **Proofreader details** in either language. Check the private reply for the public job name, current seat count and selected description. A legacy string supplies English for both languages. An object without `French` also falls back to `English`. Existing calls to `JobActions.TryRequestBrief( "press.proofreader" )` still request English.

**Browse approved jobs** requests up to three rows from page one. **Browse openings only** starts a fresh page one filtered by free seats. Previous and Next keep that filter. An opening is a snapshot. Admission checks still apply and no seat is reserved.

**Reset browser** cancels the pending callback and clears the rows and local selection without making another request. Click **Browse approved jobs** to return to the full list. Select by exact ID even when two labels match. **Read selected brief** is a separate click. Empty or malformed pages show no choices. If a read is rate limited, click the desired browse button again after the cooldown.

**Review application** shows the selected label and exact ID. Cancel keeps the selection. Only Confirm requests the job in the current menu language. A new selection, page, reset or closed visit retires the confirmation. Leave manual input untouched. Check the private host reply for admission, including any capacity change or veto since browsing.

Both picker labels are optional plain text of 1–32 characters. The French label requires a base label and falls back to it when omitted. Without a usable brief or base label the picker shows the approved display name.

### Optional uniform suggestion

The [job brief schema](../Configuration/job-briefs.schema.json) accepts a nonoriginal preset ID. Here `12` means light plum. Omit `SuggestedTint` for no suggestion. With Characters, Appearance and ExtendedTints enabled, check **Proofreader details** for `plum (light)` or `plum (légère)`. Full-strength suggestions also require FullStrengthTints. The recommendation grants no clothing permission.

Compile [CanalWardrobe.Client.cs](../../Examples/Addons/Compiled/CanalWardrobe.Client.cs) with the parent client. Close the private reply, find the **Choose** button ending in `(plum)` and choose the light preview. The other strength is a separate choice.

For an explicit **Check suggested uniform** button, use the [typed lookup](../../Code/Roleplay/Api/JobActions.SuggestedTint.cs) separately from the text brief. With `menu` bound to this spawn and `french` set from the current menu language, keep the handle in the menu owner.

```csharp
System.IDisposable pending = null;

void ClearSuggestion()
{
    pending?.Dispose();
    pending = null;
    menu.OfferSuggestedTint( null );
}

void CheckSuggestedUniform()
{
    ClearSuggestion();
    DarkRPNext.Api.JobActions.TryRequestSuggestedTint( "press.proofreader", french,
        preset => menu.OfferSuggestedTint( preset?.Id ), out pending );
}
```

Bind only the check button to `CheckSuggestedUniform`. The latest lookup supersedes the previous one. A matching unavailable reply supplies null and a dropped request may have no reply. Call `ClearSuggestion` on job or language changes and before detaching the menu on close or spawn replacement. Receiving a preset only offers a button.

For a built-in row, pass `DarkRPNext.Api.JobId.Citizen` or `DarkRPNext.Api.JobId.Courier` in place of `"press.proofreader"` in the same button callback. The tint lookup also accepts their exact IDs `drn.citizen` and `drn.courier`. All lookups share one pending handle. See the [built-in uniform example](../Configuration/builtin-jobs.uniforms.json). The built-in role must be the caller’s current job. The host checks its optional `CitizenTint` or `CourierTint` against the enabled palette. A lookup never switches jobs or applies a tint.

Use **Check my current job uniform (F6)** to compare the applied tint with the host’s suggestion for your current job. This check ignores any job you were browsing and any uncommitted preview. A missing or unavailable suggestion can return **Uniform unavailable**. The check never opens the editor or changes your outfit.

Choose **Preview suggested uniform** to open light plum. In a custom menu, the equivalent explicit click is `DarkRPNext.Api.AppearancePresets.TryPreview( "plum", light: true )`. Use the exact lowercase hue key and `light: false` for full strength. It opens Character in the M menu with that tint picked on the Appearance card; the model is not previewed. Only **Apply** requests a change. Close the menu to leave it unapplied.

The brief, application and optional-job watch APIs still require exact optional IDs. A successful local check does not establish host approval. Reading details leaves your role unchanged. Apply separately with `rp_job press.proofreader` only if you decide to join.

Click **Check job cooldown** once for the host’s current wait time. Returning to Citizen is exempt. A zero-second reply still leaves seat limits and the maintenance veto in effect. The button starts no countdown, reserves no seat and never applies for a role. Click again only when you want a fresh reading.

## Verify admission with two players

Use distinct connected accounts with ready profiles and live characters. Start as Citizens. Leave at least 0.25 seconds between requests from the same account. Check each account's own replies.

| Check | Action and expected result |
| --- | --- |
| Browse | Run `rp_job` for page one. Follow `rp_job 2` if needed. Each page lists up to four approved roles. Find `Proofreader (0/1)` and its exact application command. |
| Last seat | Both players issue `rp_job press.proofreader` as close together as possible. Exactly one should join. The other should see “Job unavailable. Use rp_job to check openings.” Verify `1/1` and compare both players' `rp status` replies. The losing player keeps their previous role. |
| Repeat and leave | The winner applies again and should see “Already employed here.” The count stays at one. Run `rp citizen` as the winner and verify `0/1`. |
| Veto with room | Create an empty `darkrp/press-closed.txt` in server data. Apply again with the seat free. Expect the generic denial and `0/1`. If another role is approved, verify that its own admission still works. |
| Reopen | Remove only the maintenance file. Retry without a catalog refresh. One player should now join. The rule does not remove an existing occupant or grant any job. |
| Rollback | In the isolated test, temporarily change the cap to zero and run `rp_jobs_refresh`. Expect a host warning and the previous `1/1` listing. Restore the valid file and refresh before the removal check. |

The role is a session label over Citizen. The example sets no salary and grants no courier rewards. With Economy enabled, the host can configure `press.proofreader` in [salary policy](../Configuration/Salaries.md) after approval. Run `rp_salary` as the worker to preview the configured amount without issuing a payment. Before withdrawing approval, remove any salary entry for this role and run `rp_salaries_reload` while the job is still active.

## Check an independent job during unload

For an isolated module test, compile [ArchiveJobs.Server.cs](../../Examples/Addons/Compiled/ArchiveJobs.Server.cs) alongside PressJobs. Define `PRESS_BINDERY_MANUAL` for PressJobs to exclude its automatic startup. Have one trusted scene owner retain separate `PressJobs` and `ArchiveJobs` instances. Require both `press.TryLoad(scene, out var pressError)` and `archive.TryLoad(out var archiveError)` to succeed before approving them. Give `archive.sorter` two seats alongside the one Proofreader seat and refresh.

1. Close the press with the maintenance file. Confirm one player is denied with a free seat. Have the other join using `rp_job archive.sorter`.
2. Remove the file and let the first player join Proofreader. Closing the press again must leave that occupant in place. A second application from the Archive worker must leave their previous role intact.
3. Withdraw only Proofreader approval and refresh successfully. Dispose the Press instance and refresh again. Verify Archive Sorter remains at `1/2`. After the former Proofreader returns to Citizen, have them apply for Archive Sorter and verify `2/2`.
4. Withdraw Archive approval, refresh, dispose its instance and refresh again. Keep unrelated entries intact.

## Retire and reload safely

Disposing the Proofreader metadata handle immediately closes new applications. With the one-seat approval still on disk, registering another `press.proofreader` leaves it closed until a successful `rp_jobs_refresh`. Restore the maintenance rule before refreshing. Removing the maintenance file alone only reopens a job whose registration is already approved.

1. While the module and rule are still loaded, remove the `press.proofreader` entry. If it was the only entry, write `{}`. Deleting the file or leaving a disabled entry that still references missing metadata can cause a later refresh to fail.
2. Run `rp_jobs_refresh` and verify success. Confirm that browsing omits Proofreader and its exact command is denied. Allow the server's next reconciliation tick, normally about one second, then verify the former occupant's `rp status` shows Citizen. Stop here if approval removal failed.
3. Tear down the scene. The example disposes both registrations. For a full removal, rebuild without the example, start a fresh scene and refresh. Expect no Proofreader listing and no missing-definition error.
4. To verify clean re-registration, load the example again with approval still absent. Check for a successful registration without duplicate warnings. Restore the one-seat approval, refresh and repeat the open-seat veto. Also repeat a scene change within one server process to catch stale registrations that a process restart would hide.

## Evidence to record

Record server build, scene, refresh results, both players' role and occupancy before and after each attempt, and whether a third observer saw private replies. The isolated example checks use simulated scene, storage and connection state. Live command delivery, simultaneous applications, reconciliation timing and hotload require dedicated verification.
