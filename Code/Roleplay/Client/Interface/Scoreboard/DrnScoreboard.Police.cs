using System;
using Sandbox;
using Row = DarkRPNext.Client.DrnRosterModel.Row;

namespace DarkRPNext.Client;

/// <summary>
/// Police actions on the roster's player card (Government cf203bb, 26adc9f): Fine, Arrest and Release the chosen player.
/// Shown only while the host says the viewer is on duty as police (DrnGovernmentStatus.IsPolice); staff with custody
/// grants see Arrest and Release too. Every action is one GameManager.RequestGovernmentAction; the host checks role,
/// distance, cooldown, money and custody, and its result line (DrnGovernmentText) is notified as sent.
/// </summary>
public partial class DrnScoreboard
{
	private bool police;
	private bool mayor;
	// A demotion vote is running somewhere (Government 672de5cc); only one at a time, so the card hides the start action.
	private bool demotionRunning;
	// The card the demotion reason is being typed on, and the reason.
	private Guid demoteFor;
	private string demoteReason = "";
	private int fineMin, fineMax;
	private string policeReason = "", fineAmount = "";
	private Guid policeRequest;
	private RealTimeUntil policeUntil;
	private string policeStatus;
	private bool policeWarning;
	private Guid policeTarget;

	private bool PoliceBusy => policeRequest != Guid.Empty;

	private void StartPolice()
	{
#if !SERVER
		GameManager.GovernmentStatusReply -= PoliceStatus;
		GameManager.GovernmentStatusReply += PoliceStatus;
		GameManager.GovernmentResultReply -= PoliceResult;
		GameManager.GovernmentResultReply += PoliceResult;
		GameManager.RequestGovernmentStatus( Guid.NewGuid() );
#endif
	}

	private void StopPolice()
	{
#if !SERVER
		GameManager.GovernmentStatusReply -= PoliceStatus;
		GameManager.GovernmentResultReply -= PoliceResult;
#endif
		// A closed roster's status is stale: the next open asks again before showing police actions.
		police = false;
		mayor = false;
		demotionRunning = false;
		demoteFor = Guid.Empty;
		fineMin = fineMax = 0;
		policeRequest = Guid.Empty;
	}

#if !SERVER
	// Pushes arrive with other request ids too; any status is the viewer's current one.
	private void PoliceStatus( Guid request, DrnGovernmentStatus status )
	{
		police = status.IsPolice;
		mayor = status.IsMayor;
		demotionRunning = status.Demotion is not null;
		fineMin = status.FineMin;
		fineMax = status.FineMax;
		StateHasChanged();
	}

	private void PoliceResult( Guid request, DrnGovernmentAction action, DrnGovernmentRefusal refusal, string message )
	{
		if ( request == Guid.Empty || request != policeRequest ) return;
		policeRequest = Guid.Empty;
		policeStatus = null;
		var refused = refusal != DrnGovernmentRefusal.None;
		DrnNotify.Show( refused ? DrnNotifyKind.Warning : DrnNotifyKind.Success,
			string.IsNullOrWhiteSpace( message ) ? (refused ? DrnGovernmentText.Reason( refusal ) : "Done.") : message.Trim(), key: "police" );
		if ( !refused ) { policeReason = ""; fineAmount = ""; }
		StateHasChanged();
	}
#endif

	private void TickPolice()
	{
		if ( PoliceBusy && policeUntil <= 0 )
		{
			policeRequest = Guid.Empty;
			policeStatus = null;
			DrnNotify.Show( DrnNotifyKind.Error, "The server didn't answer. Try again.", key: "police" );
		}
	}

	/// <summary>The line under the actions (a request under way, or what the form still needs) belongs to one player.</summary>
	private string PoliceStatusFor( Row row ) => row.Id == policeTarget ? policeStatus : null;

	private string FineHint => fineMax > 0 ? $"{DrnMoney.Text( fineMin )}–{DrnMoney.Text( fineMax )}" : null;

	private bool ReasonOk => (policeReason ?? "").Trim().Length is >= 3 and <= 120;

	private bool FineOk => int.TryParse( fineAmount, out var amount ) && amount >= fineMin && amount <= fineMax && fineMax > 0;

	private void Fine( Row row )
	{
		if ( !ReasonOk ) { Warn( row, "Give a reason (3–120 characters)." ); return; }
		if ( !FineOk ) { Warn( row, fineMax > 0 ? $"Fines are {DrnMoney.Text( fineMin )}–{DrnMoney.Text( fineMax )}." : "Fines are not available." ); return; }
		Police( row, "Fining…", Act.Fine, int.Parse( fineAmount ) );
	}

	private void Arrest( Row row )
	{
		if ( !ReasonOk ) { Warn( row, "Give a reason (3–120 characters)." ); return; }
		Police( row, "Arresting…", Act.Arrest, 0 );
	}

	private void Release( Row row ) => Police( row, "Releasing…", Act.Release, 0 );

	// Warrants: police on duty or the Mayor. Issue needs a reason; the host picks the default length (minutes 0).
	private void IssueWarrant( Row row )
	{
		if ( !ReasonOk ) { Warn( row, "Give a reason (3–120 characters)." ); return; }
		Police( row, "Issuing warrant…", Act.Warrant, 0 );
	}

	private void RevokeWarrant( Row row ) => Police( row, "Revoking warrant…", Act.Revoke, 0 );

	private bool CanWarrant => police || mayor;

	// Government 96dd953: the wanted list every client keeps from the pushed government status (StartPolice asks once on open).
	private static DrnWarrantRow? WantedFor( Row row ) => row.Account > 0 ? DrnWanted.Find( row.Account ) : null;

	// "Wanted: reason · by Officer · 12 min left"
	private static string WantedLine( DrnWarrantRow w )
	{
		var left = DrnWanted.SecondsLeft( w.Account );
		var text = string.IsNullOrWhiteSpace( w.Reason ) ? "Wanted" : $"Wanted: {w.Reason.Trim()}";
		if ( !string.IsNullOrWhiteSpace( w.IssuedBy ) ) text += $" · by {w.IssuedBy.Trim()}";
		if ( left > 0 ) text += $" · {DrnFormat.Duration( left )} left";
		return text;
	}

	private enum Act { Fine, Arrest, Release, Warrant, Revoke, Demote }

	private void Police( Row row, string sending, Act act, int amount )
	{
		// Revoke for a player who has left goes by account (Government: target Guid.Empty, SteamID64 as text).
		var target = Current( row );
		if ( PoliceBusy || row.Self || (act == Act.Revoke ? row.Account <= 0 : target is null) ) return;
		policeTarget = row.Id;
		policeRequest = Guid.NewGuid();
		policeUntil = 10f;
		policeStatus = sending;
		policeWarning = false;
#if !SERVER
		var action = act switch
		{
			Act.Fine => DrnGovernmentAction.Fine, Act.Arrest => DrnGovernmentAction.Arrest, Act.Warrant => DrnGovernmentAction.IssueWarrant,
			Act.Revoke => DrnGovernmentAction.RevokeWarrant, Act.Demote => DrnGovernmentAction.Demote, _ => DrnGovernmentAction.Release
		};
		var text = act switch { Act.Release => "", Act.Revoke => target is null ? row.Account.ToString( System.Globalization.CultureInfo.InvariantCulture ) : "", Act.Demote => demoteReason.Trim(), _ => policeReason.Trim() };
		GameManager.RequestGovernmentAction( action, target?.Id ?? Guid.Empty, text, 0, amount, policeRequest );
#endif
	}

	// Demotion vote (Docs/Voting/Demotion.md): any player may start one on another player who holds a job. The host checks
	// player count, cooldown, exemptions and custody and answers with a refusal line.
	private bool CanStartDemotion( Row row ) => !row.Self && row.Individual && row.JobOrder != 0 && !demotionRunning;

	private bool ComposingDemotion( Row row ) => demoteFor == row.Id && demoteFor != Guid.Empty;

	private void BeginDemotion( Row row )
	{
		demoteFor = row.Id;
		demoteReason = "";
	}

	private void CancelDemotion() => demoteFor = Guid.Empty;

	private void StartDemotion( Row row )
	{
		if ( (demoteReason ?? "").Trim().Length is < 5 or > 120 ) { Warn( row, "Give a reason (5–120 characters)." ); return; }
		Police( row, "Starting the vote…", Act.Demote, 0 );
		demoteFor = Guid.Empty;
	}

	private void Warn( Row row, string text )
	{
		policeTarget = row.Id;
		policeStatus = text;
		policeWarning = true;
	}

	private int PoliceHash() => HashCode.Combine( HashCode.Combine( police, mayor, DrnWanted.Revision, demotionRunning, demoteFor, demoteReason ), fineMin, fineMax, policeReason, fineAmount, PoliceBusy, policeStatus, policeTarget );
}
