using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Jobs page: open positions at businesses (Docs/Business-Plan.md section 5, "Finding places"). Reads Business's
/// <c>RequestBusinessOpenings</c> → <c>BusinessOpeningsReply</c>. A joinable row (an open role at a city-owned service)
/// joins at once with <c>RequestBusinessJoin</c>; any other row sends <c>RequestBusinessApply</c>, which records an
/// application (Business 894ef938) that whoever can hire answers on the Business page. The player's own applications
/// (<c>RequestBusinessApplications("")</c>) show on their rows and in a Your applications card, and a pending one can be
/// withdrawn (<c>RequestApplicationWithdraw</c>). All answer through <c>BusinessResultReply</c>.
/// </summary>
public partial class DrnJobsPage
{
	private List<DrnBusinessOpeningRow> openings = new();
	private Guid openingsRequest;
	private Guid openingAction;
	private string openingKey;
	private double openingSince;
	private string openingStatus;
	private string openingStatusKey;
	private List<DrnBusinessApplicationRow> myApplications = new();
	private Guid myApplicationsRequest;
	private string noteFor;
	private string noteText = "";

	private string NoteError => DrnApplicationRules.CleanNote( noteText ) is null ? $"Keep it under {DrnApplicationRules.MaxNoteLength} characters." : null;

	private static string OpeningKey( DrnBusinessOpeningRow row ) => $"{row.BusinessId}/{row.RoleId}";

	private List<DrnBusinessOpeningRow> VisibleOpenings
	{
		get
		{
			var term = filter?.Trim() ?? "";
			return openings.Where( o => term.Length == 0 || o.RoleName.Contains( term, StringComparison.OrdinalIgnoreCase )
				|| o.BusinessName.Contains( term, StringComparison.OrdinalIgnoreCase ) ).ToList();
		}
	}

	private static string OpeningIcon( DrnBusinessOpeningRow row ) => row.Group switch
	{
		DrnBusinessGroup.Store => "storefront",
		DrnBusinessGroup.Medical => "medical_services",
		DrnBusinessGroup.Government => "account_balance",
		_ => "handyman",
	};

	private string OpeningDetail( DrnBusinessOpeningRow row )
	{
		if ( openingStatusKey == OpeningKey( row ) && !string.IsNullOrEmpty( openingStatus ) ) return openingStatus;
		if ( PendingFor( row ) is { } mine ) return $"{row.BusinessName} · applied {Ago( mine.Applied )} · waiting for an answer";
		var parts = new List<string> { row.BusinessName };
		if ( row.CutPercent > 0 ) parts.Add( $"{row.CutPercent}% cut" );
		if ( row.Wage > 0 ) parts.Add( $"{DrnFormat.Money( row.Wage )} wage" );
		parts.Add( row.Free == 1 ? "1 seat open" : $"{row.Free} seats open" );
		return string.Join( " · ", parts );
	}

	private string OpeningButton( DrnBusinessOpeningRow row ) =>
		openingKey == OpeningKey( row ) ? "Sending…" : PendingFor( row ) is not null ? "Withdraw" : row.Joinable ? "Join" : "Apply";

	private void LoadOpenings()
	{
		SubscribeOpenings();
		openingsRequest = Guid.NewGuid();
#if !SERVER
		GameManager.RequestBusinessOpenings( openingsRequest );
#endif
		LoadMyApplications();
	}

	private void TakeOpening( DrnBusinessOpeningRow row )
	{
		if ( openingAction != Guid.Empty ) return;
		// Apply opens the note row first; Send application there sends it.
		if ( !row.Joinable && PendingFor( row ) is null && noteFor != OpeningKey( row ) )
		{
			noteFor = OpeningKey( row );
			noteText = "";
			return;
		}
		noteFor = null;
		SubscribeOpenings();
		openingAction = Guid.NewGuid();
		openingKey = OpeningKey( row );
		openingSince = RealTime.NowDouble;
		openingStatus = null;
#if !SERVER
		if ( PendingFor( row ) is { } mine ) GameManager.RequestApplicationWithdraw( mine.Id, openingAction );
		else if ( row.Joinable ) GameManager.RequestBusinessJoin( row.BusinessId, openingAction );
		else GameManager.RequestBusinessApply( row.BusinessId, row.RoleId, openingAction, DrnApplicationRules.CleanNote( noteText ) ?? "" );
#endif
	}

	private void ReceiveOpenings( Guid request, IReadOnlyList<DrnBusinessOpeningRow> rows )
	{
		if ( request != openingsRequest ) return;
		openings = rows.OrderBy( r => r.BusinessName, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.RoleName, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	private void ReceiveOpeningResult( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( request != openingAction ) return;
		openingAction = Guid.Empty;
		openingStatusKey = openingKey;
		openingKey = null;
		var good = refusal == DrnBusinessRefusal.None;
		openingStatus = good
			? action == DrnBusinessAction.Join ? "Joined. Manage it on the Business page."
				: action == DrnBusinessAction.ApplicationWithdraw ? "Application withdrawn."
				: "Applied. The business answers on its Business page; you'll get a notice."
			: refusal == DrnBusinessRefusal.NotOnline ? "Nobody who can hire is in the city right now."
			: DrnBusinessText.Reason( refusal );
		if ( good ) LoadOpenings();
	}

	// ------------------------------------------------------------------ your applications

	private DrnBusinessApplicationRow? PendingFor( DrnBusinessOpeningRow row )
	{
		foreach ( var a in myApplications )
			if ( a.State == DrnApplicationState.Pending && a.BusinessId == row.BusinessId && a.RoleId == row.RoleId ) return a;
		return null;
	}

	// Pending ones, plus anything answered in the last day.
	private IReadOnlyList<DrnBusinessApplicationRow> MyApplicationRows
	{
		get
		{
			var dayAgo = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 86400;
			return myApplications.Where( a => a.State == DrnApplicationState.Pending || a.Applied >= dayAgo )
				.OrderByDescending( a => a.State == DrnApplicationState.Pending ).ThenByDescending( a => a.Applied ).ToList();
		}
	}

	private static string Ago( long unix )
	{
		var seconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - unix;
		return seconds < 60 ? "just now" : $"{DrnFormat.Duration( seconds )} ago";
	}

	private string MyApplicationDetail( DrnBusinessApplicationRow a )
	{
		var key = $"{a.BusinessId}/{a.RoleId}";
		if ( openingStatusKey == key && !string.IsNullOrEmpty( openingStatus ) ) return openingStatus;
		return a.State == DrnApplicationState.Pending
			? $"{a.BusinessName} · applied {Ago( a.Applied )} · waiting for an answer"
			: $"{a.BusinessName} · {DrnApplicationRules.StateText( a.State )}";
	}

	private static DrnBadge.Tone MyApplicationTone( DrnApplicationState state ) => state switch
	{
		DrnApplicationState.Accepted => DrnBadge.Tone.Success,
		DrnApplicationState.Declined => DrnBadge.Tone.Danger,
		_ => DrnBadge.Tone.Neutral,
	};

	private void LoadMyApplications()
	{
		SubscribeOpenings();
		myApplicationsRequest = Guid.NewGuid();
#if !SERVER
		GameManager.RequestBusinessApplications( "", myApplicationsRequest );
#endif
	}

	private void ReceiveMyApplications( Guid request, string business, IReadOnlyList<DrnBusinessApplicationRow> rows )
	{
		if ( request != myApplicationsRequest || !string.IsNullOrEmpty( business ) ) return;
		myApplicationsRequest = Guid.Empty;
		myApplications = rows?.ToList() ?? new();
	}

	private void WithdrawApplication( DrnBusinessApplicationRow a )
	{
		if ( openingAction != Guid.Empty || a.State != DrnApplicationState.Pending ) return;
		SubscribeOpenings();
		openingAction = Guid.NewGuid();
		openingKey = $"{a.BusinessId}/{a.RoleId}";
		openingSince = RealTime.NowDouble;
		openingStatus = null;
#if !SERVER
		GameManager.RequestApplicationWithdraw( a.Id, openingAction );
#endif
	}

	private void TickOpenings()
	{
		if ( openingAction != Guid.Empty && RealTime.NowDouble - openingSince > ReplySeconds )
		{
			openingAction = Guid.Empty;
			openingStatusKey = openingKey;
			openingKey = null;
			openingStatus = "No answer from the server. Try again.";
		}
	}

	private void HashOpenings( ref HashCode hash )
	{
		hash.Add( openingKey );
		hash.Add( noteFor );
		hash.Add( noteText );
		hash.Add( openingStatus );
		hash.Add( openingStatusKey );
		foreach ( var row in openings ) hash.Add( row );
		foreach ( var a in myApplications ) hash.Add( a );
	}

#if !SERVER
	private bool openingsSubscribed;
#endif

	private void SubscribeOpenings()
	{
#if !SERVER
		if ( openingsSubscribed ) return;
		openingsSubscribed = true;
		GameManager.BusinessOpeningsReply += ReceiveOpenings;
		GameManager.BusinessResultReply += ReceiveOpeningResult;
		GameManager.BusinessApplicationsReply += ReceiveMyApplications;
#endif
	}

	private void UnsubscribeOpenings()
	{
#if !SERVER
		if ( !openingsSubscribed ) return;
		openingsSubscribed = false;
		GameManager.BusinessOpeningsReply -= ReceiveOpenings;
		GameManager.BusinessResultReply -= ReceiveOpeningResult;
		GameManager.BusinessApplicationsReply -= ReceiveMyApplications;
#endif
	}
}
