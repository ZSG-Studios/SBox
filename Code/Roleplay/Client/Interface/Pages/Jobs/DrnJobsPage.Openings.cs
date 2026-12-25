using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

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
	private string openingStatusKey;
	private List<DrnBusinessApplicationRow> myApplications = new();
	private Guid myApplicationsRequest;
	private int openingVersion;
	private double openingReadAt;
	private bool ReadingOpenings => openingsRequest != Guid.Empty || myApplicationsRequest != Guid.Empty;
	private bool OpeningBusy => openingAction != Guid.Empty || ReadingOpenings;
	private bool OpeningDelayed => ReadingOpenings && RealTime.NowDouble - openingReadAt > ReplySeconds;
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

	// Every open role applied for: the card stays and says so. A search hides it, as for any search with no match.
	private bool AppliedEverywhere => openings.Count > 0 && string.IsNullOrWhiteSpace( filter ) && openings.All( o => PendingFor( o ) != null );

	private static string OpeningIcon( DrnBusinessOpeningRow row ) => row.Group switch
	{
		DrnBusinessGroup.Store => "storefront",
		DrnBusinessGroup.Medical => "medical_services",
		DrnBusinessGroup.Government => "account_balance",
		_ => "handyman",
	};

	// The row of an action that got no answer says so while both lists are read again.
	private string OpeningMessage( string key ) =>
		openingStatusKey == key && ReadingOpenings ? "No reply. Checking openings and applications…" : null;

	private string OpeningDetail( DrnBusinessOpeningRow row )
	{
		if ( OpeningMessage( OpeningKey( row ) ) is { } message ) return message;
		if ( PendingFor( row ) is { } mine ) return $"{row.BusinessName} · applied {Ago( mine.Applied )} · waiting for an answer";
		var parts = new List<string> { row.BusinessName };
		if ( row.CutPercent > 0 ) parts.Add( $"{row.CutPercent}% cut" );
		if ( row.Wage > 0 ) parts.Add( $"{DrnFormat.Money( row.Wage )} wage" );
		parts.Add( row.Free == 1 ? "1 seat open" : $"{row.Free} seats open" );
		return string.Join( " · ", parts );
	}

	private bool CurrentOpening( int version ) =>
		version == openingVersion && Bound && this.IsValid() && !IsDeleting && IsVisible && !OpeningBusy;

	private bool CurrentRole( int version, DrnBusinessOpeningRow row ) =>
		CurrentOpening( version ) && VisibleOpenings.Contains( row );

	private void LoadOpenings()
	{
		openingVersion++;
		SubscribeOpenings();
		openingReadAt = RealTime.NowDouble;
		// Arm both reads before either call. The editor can answer synchronously.
		openingsRequest = Guid.NewGuid();
		myApplicationsRequest = Guid.NewGuid();
#if !SERVER
		GameManager.RequestBusinessOpenings( openingsRequest );
		GameManager.RequestBusinessApplications( "", myApplicationsRequest );
#endif
	}

	private void ChooseOpening( int version, DrnBusinessOpeningRow row, DrnBusinessApplicationRow? rendered )
	{
		if ( !CurrentRole( version, row ) ) return;
		if ( rendered is { } mine )
		{
			if ( PendingFor( row ) == mine ) WithdrawApplication( version, mine );
			return;
		}
		TakeOpening( version, row, false );
	}

	private void TakeOpening( int version, DrnBusinessOpeningRow row, bool sending )
	{
		if ( !CurrentRole( version, row ) || PendingFor( row ) != null ) return;
		if ( sending != (noteFor == OpeningKey( row )) || (sending && (row.Joinable || NoteError != null)) ) return;
		openingVersion++;
		if ( !row.Joinable && !sending )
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
		openingStatusKey = null;
#if !SERVER
		if ( row.Joinable ) GameManager.RequestBusinessJoin( row.BusinessId, openingAction );
		else GameManager.RequestBusinessApply( row.BusinessId, row.RoleId, openingAction, DrnApplicationRules.CleanNote( noteText ) ?? "" );
#endif
	}

	private void ReceiveOpenings( Guid request, IReadOnlyList<DrnBusinessOpeningRow> rows )
	{
		if ( !Bound || request == Guid.Empty || request != openingsRequest ) return;
		openingsRequest = Guid.Empty;
		if ( !ReadingOpenings ) openingStatusKey = null;
		openingVersion++;
		openings = rows.OrderBy( r => r.BusinessName, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.RoleName, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	private void ReceiveOpeningResult( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( !Bound || request == Guid.Empty || request != openingAction ) return;
		if ( RecoverTimedOutOpening() ) return;
		openingVersion++;
		openingAction = Guid.Empty;
		openingStatusKey = openingKey = null;
		var good = refusal == DrnBusinessRefusal.None;
		DrnNotify.Show( good ? DrnNotifyKind.Success : DrnNotifyKind.Warning, good
			? action == DrnBusinessAction.Join ? "Joined. Manage it on the Business page."
				: action == DrnBusinessAction.ApplicationWithdraw ? "Application withdrawn."
				: "Applied. The business answers on its Business page; you'll get a notice."
			: refusal == DrnBusinessRefusal.NotOnline ? "Nobody who can hire is in the city right now."
			: DrnBusinessText.Reason( refusal ), key: "job-openings" );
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

	private static string Ago( long unix ) => DrnFormat.Ago( unix );

	private string MyApplicationDetail( DrnBusinessApplicationRow a )
	{
		var key = $"{a.BusinessId}/{a.RoleId}";
		if ( OpeningMessage( key ) is { } message ) return message;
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

	private void ReceiveMyApplications( Guid request, string business, IReadOnlyList<DrnBusinessApplicationRow> rows )
	{
		if ( !Bound || request == Guid.Empty || request != myApplicationsRequest || !string.IsNullOrEmpty( business ) ) return;
		myApplicationsRequest = Guid.Empty;
		if ( !ReadingOpenings ) openingStatusKey = null;
		openingVersion++;
		myApplications = rows?.Where( a => a.Applicant == account && a.Id != Guid.Empty ).ToList() ?? new();
		if ( myApplications.Any( a => a.State == DrnApplicationState.Pending && noteFor == $"{a.BusinessId}/{a.RoleId}" ) )
			noteFor = null;
	}

	private void WithdrawApplication( int version, DrnBusinessApplicationRow a )
	{
		if ( !CurrentOpening( version ) || a.Applicant != account || a.Id == Guid.Empty ||
			a.State != DrnApplicationState.Pending || !myApplications.Contains( a ) ) return;
		openingVersion++;
		SubscribeOpenings();
		openingAction = Guid.NewGuid();
		openingKey = $"{a.BusinessId}/{a.RoleId}";
		openingSince = RealTime.NowDouble;
		openingStatusKey = null;
#if !SERVER
		GameManager.RequestApplicationWithdraw( a.Id, openingAction );
#endif
	}

	private void TickOpenings() => RecoverTimedOutOpening();

	private bool RecoverTimedOutOpening()
	{
		if ( openingAction == Guid.Empty || RealTime.NowDouble - openingSince <= ReplySeconds ) return false;
		// The host may have committed the change. Retire the action before re-reading both lists.
		openingAction = Guid.Empty;
		openingStatusKey = openingKey;
		openingKey = null;
		LoadOpenings();
		return true;
	}

	private void RetryOpenings( int version )
	{
		if ( version != openingVersion || !Bound || !this.IsValid() || IsDeleting || !IsVisible ||
			openingAction != Guid.Empty || !OpeningDelayed ) return;
		LoadOpenings();
	}

	private void HashOpenings( ref HashCode hash )
	{
		hash.Add( openingVersion );
		hash.Add( OpeningBusy );
		hash.Add( OpeningDelayed );
		hash.Add( openingKey );
		hash.Add( noteFor );
		hash.Add( noteText );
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
