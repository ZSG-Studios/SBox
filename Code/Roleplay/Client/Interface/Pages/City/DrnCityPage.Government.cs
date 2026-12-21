using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The City page's Government and Permits tabs, from Government's RequestGovernmentStatus (Mayor, term,
/// emergency, announcements, permits and what the reader may do). Every control sends one RequestGovernmentAction and
/// shows "waiting" until the host answers; only refusal None means it was applied. Repeal sits on Overview's law rows.</summary>
public partial class DrnCityPage
{
	private const string GovernmentTab = "government", PermitsTab = "permits";
	private const int AnnounceMax = 200, ReasonMax = 120, MaxEmergencyMinutes = 240;

	private enum GovLoad { NotRead, Loading, Ready, Error }

	private GovLoad govLoad = GovLoad.NotRead;
	private DrnGovernmentStatus gov;
	private Guid govToken, govActionToken;
	private DrnGovernmentAction govActionKind;
	private string govActionKey;
	private RealTimeSince sinceGov, sinceGovAction, sinceGovReply, sinceGovClock;
	/// <summary>Result line per card ("announce", "emergency", "permits", "laws"); failed lines show in the danger colour.</summary>
	private readonly Dictionary<string, (string Text, bool Failed)> govNotes = new();

	private string announceDraft = "", emergencyReason = "", emergencyMinutes = "30";
	private string emergencyKind = ((byte)DrnEmergencyKind.Lockdown).ToString( CultureInfo.InvariantCulture );
	private sealed record EmergencyReview( Guid Id );
	private EmergencyReview confirmEndEmergency;
	private CivicViewer governmentAudience;
	private long targetAccount;
	private Connection permitTarget;
	private Guid targetId;
	private string permitChoice;
	private long checkedPermitExpiry;
	private bool governmentReviewStale;
	/// <summary>Law id whose Repeal waits for a second press.</summary>
	private string confirmRepeal;

	private void OpenGovernment()
	{
		if ( govLoad is GovLoad.NotRead or GovLoad.Error ) RequestGovernment( false );
	}

	private async System.Threading.Tasks.Task RequestGovernmentSoon()
	{
		await GameTask.DelaySeconds( 0.6f );
		if ( !this.IsValid() || IsDeleting || govLoad != GovLoad.NotRead || govToken != Guid.Empty ) return;
		RequestGovernment( true );
	}

	private bool GovernmentBound => governmentAudience?.Current == true;

	private void ClearPermitSelection()
	{
		permitChoice = null;
		permitTarget = null;
		targetId = Guid.Empty;
		targetAccount = 0;
	}

	private void RetireGovernmentAudience()
	{
		governmentAudience = null;
		confirmEndEmergency = null;
		ClearPermitSelection();
		checkedPermitExpiry = 0;
		governmentReviewStale = false;
		govNotes.Remove( "permits" );
		govNotes.Remove( "issue" );
		govNotes.Remove( "emergency" );
		if ( govActionKey is "permits" or "issue" or "emergency" ) govActionToken = Guid.Empty;
		// The shared status includes the previous reader's holdings and permissions.
		gov = default;
		govToken = Guid.Empty;
		govLoad = GovLoad.NotRead;
		Changed();
	}

	private void RequestGovernment( bool quiet )
	{
		if ( governmentAudience is not null && !GovernmentBound ) RetireGovernmentAudience();
		var viewer = governmentAudience ?? Viewer();
		if ( !Connected() || viewer?.Current != true )
		{
			if ( !quiet ) govLoad = GovLoad.Error;
			Changed();
			return;
		}
		governmentAudience = viewer;
		if ( !quiet ) govLoad = GovLoad.Loading;
		govToken = Guid.NewGuid();
		sinceGov = 0;
		AskGovernment( govToken );
		Changed();
	}

	private void ReceiveGovernment( Guid token, DrnGovernmentStatus status )
	{
#if !SERVER
		if ( DevHeld ) return;
#endif
		// The host also pushes status unasked (arrest, emergency, each demotion ballot) with its own id: take it once loaded.
		if ( token == Guid.Empty || !GovernmentBound || (token != govToken && govLoad != GovLoad.Ready) ) return;
		if ( !status.CanIssuePermits ) ClearPermitSelection();
		else if ( permitChoice is not null )
		{
			var previous = gov.Permits?.FirstOrDefault( p => p.Id == permitChoice );
			if ( previous is not { } row || status.Permits?.Contains( row ) != true ) permitChoice = null;
		}
		if ( token == govToken )
		{
			govToken = Guid.Empty;
			governmentReviewStale = false;
		}
		gov = status;
		govLoad = GovLoad.Ready;
		sinceGovReply = 0;
		if ( !gov.IsMayor || !EmergencyActive || confirmEndEmergency?.Id != gov.EmergencyId ) confirmEndEmergency = null;
		if ( gov.Demotion is null ) govNotes.Remove( DemoteCard );
		if ( gov.IsMayor ) _ = RequestChoicesSoon();
		else { enactable = Array.Empty<DrnMayorChoice>(); openable = Array.Empty<DrnMayorChoice>(); }
		Changed();
	}

	private void TickGovernment()
	{
		if ( governmentAudience is not null && !GovernmentBound )
		{
			RetireGovernmentAudience();
			if ( tab is PermitsTab or GovernmentTab ) RequestGovernment( false );
		}
		if ( govToken != Guid.Empty && sinceGov > ReplyTimeout )
		{
			govToken = Guid.Empty;
			if ( govLoad == GovLoad.Loading ) govLoad = GovLoad.Error;
			Changed();
		}
		if ( govActionToken != Guid.Empty && sinceGovAction > ReplyTimeout )
		{
			govActionToken = Guid.Empty;
			GovNote( govActionKey, "The server didn't answer. Nothing changed.", true );
		}
		// Countdowns (term, emergency, permit expiry) redraw once a second from the last reply.
		if ( tab is (GovernmentTab or PermitsTab) && govLoad == GovLoad.Ready && sinceGovClock > 1f )
		{
			sinceGovClock = 0;
			if ( tab == PermitsTab && !governmentReviewStale && !GovBusy && govToken == Guid.Empty && Connected() )
			{
				// The local clock can trigger a read, but only a host reply can clear Held.
				var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				var expired = (gov.Permits ?? Array.Empty<DrnPermitRow>()).Where( p => p.Held && p.ExpiresUnix > 0 && p.ExpiresUnix <= now )
					.Select( p => p.ExpiresUnix ).DefaultIfEmpty().Max();
				var refresh = expired != 0 && expired != checkedPermitExpiry;
				checkedPermitExpiry = expired;
				if ( refresh ) RequestGovernment( true );
			}
			Changed();
		}
	}

	private void RefreshGovernmentReview( CivicViewer reader )
	{
		if ( !governmentReviewStale || !ReferenceEquals( reader, governmentAudience ) || !GovernmentBound ||
			!this.IsValid() || IsDeleting || !IsVisible || tab is not (GovernmentTab or PermitsTab) ||
			GovBusy || govToken != Guid.Empty ) return;
		RequestGovernment( true );
	}

	private bool GovBusy => govActionToken != Guid.Empty;

	private void Act( string card, DrnGovernmentAction action, Guid target = default, string text = "", int number = 0, int amount = 0 )
	{
		if ( GovBusy ) return;
		if ( !Connected() ) { GovNote( card, "Not sent. You're not connected to the city right now.", true ); return; }
		govActionToken = Guid.NewGuid();
		govActionKind = action;
		govActionKey = card;
		sinceGovAction = 0;
		govNotes.Remove( card );
		SendGovernment( action, target, text ?? "", number, amount, govActionToken );
		Changed();
	}

	private void ReceiveGovernmentResult( Guid request, DrnGovernmentAction action, DrnGovernmentRefusal refusal, string message )
	{
		if ( request == Guid.Empty || request != govActionToken || action != govActionKind ) return;
		if ( (govActionKey is "permits" or "issue" or "emergency") && !GovernmentBound ) return;
		govActionToken = Guid.Empty;
		if ( refusal == DrnGovernmentRefusal.InvalidInput &&
			action is (DrnGovernmentAction.ApplyPermit or DrnGovernmentAction.IssuePermit or DrnGovernmentAction.EndEmergency) )
		{
			// Keep the host's specific explanation. Only a new status read can reopen reviewed actions.
			governmentReviewStale = true;
			govToken = Guid.Empty;
			confirmEndEmergency = null;
			ClearPermitSelection();
			GovNote( govActionKey, string.IsNullOrWhiteSpace( message ) ? DrnGovernmentText.Reason( refusal ) : message, true );
			return;
		}
		var done = refusal == DrnGovernmentRefusal.None;
		GovNote( govActionKey, done ? (string.IsNullOrWhiteSpace( message ) ? "Done." : message) : DrnGovernmentText.Reason( refusal ), !done );
		if ( done )
		{
			if ( action == DrnGovernmentAction.Announce ) announceDraft = "";
			if ( action == DrnGovernmentAction.DeclareEmergency ) emergencyReason = "";
			if ( action is DrnGovernmentAction.RepealLaw or DrnGovernmentAction.EnactLaw ) { lawRows.Clear(); laws = LawState.Loading; _ = NextLawPage( 1 ); }
			RequestGovernment( true );
		}
	}

	private void GovNote( string card, string text, bool failed )
	{
		if ( card is null ) return;
		govNotes[card] = (text, failed);
		Changed();
	}

	private string GovNoteText( string card ) => govNotes.TryGetValue( card, out var note ) ? note.Text : null;

	private string GovNoteClass( string card ) =>
		govNotes.TryGetValue( card, out var note ) && note.Failed ? "drn-caption drn-danger-text" : "drn-caption drn-muted";

	private bool Waiting( string card ) => GovBusy && govActionKey == card;

	// ---- seconds left, counted down from the last reply ----

	private long Left( int seconds ) => Math.Max( 0L, seconds - (long)(float)sinceGovReply );

	private string MayorTitle() => gov.Mayor == 0 ? "No Mayor in office" : string.IsNullOrWhiteSpace( gov.MayorName ) ? "Mayor" : gov.MayorName;

	private string MayorDetail() => gov.Mayor == 0 ? "The default budget and laws apply" :
		gov.TermSecondsLeft > 0 ? $"Term ends in {DrnFormat.Duration( Left( gov.TermSecondsLeft ) )}" : "Mayor";

	private bool EmergencyActive => gov.Emergency != DrnEmergencyKind.None;

	private string EmergencyTitle() => DrnGovernmentText.Emergency( gov.Emergency );

	private string EmergencyDetail()
	{
		var reason = string.IsNullOrWhiteSpace( gov.EmergencyReason ) ? null : gov.EmergencyReason;
		var left = gov.EmergencySecondsLeft > 0 ? $"Ends in {DrnFormat.Duration( Left( gov.EmergencySecondsLeft ) )}" : null;
		return string.Join( " · ", new[] { reason, left }.Where( x => x is not null ) );
	}

	private string CustodyDetail() =>
		$"{(string.IsNullOrWhiteSpace( gov.CustodyReason ) ? "In custody" : gov.CustodyReason)} · {DrnFormat.Duration( Left( gov.CustodySecondsLeft ) )} left";

	// ---- Mayor controls ----

	private static IReadOnlyList<DrnTabs.Tab> EmergencyKinds() =>
	[
		new( ((byte)DrnEmergencyKind.Lockdown).ToString( CultureInfo.InvariantCulture ), "Lockdown" ),
		new( ((byte)DrnEmergencyKind.Curfew).ToString( CultureInfo.InvariantCulture ), "Curfew" ),
		new( ((byte)DrnEmergencyKind.Disaster).ToString( CultureInfo.InvariantCulture ), "Disaster" ),
	];

	private bool CanAnnounce => gov.IsMayor && !GovBusy && announceDraft.Trim().Length > 0;

	private void Announce() { if ( CanAnnounce ) Act( "announce", DrnGovernmentAction.Announce, text: announceDraft.Trim() ); }

	private string MinutesError() => Whole( emergencyMinutes ) is { } m && m >= 1 && m <= MaxEmergencyMinutes ? null : $"1 to {MaxEmergencyMinutes} minutes";

	private bool CanDeclare => gov.IsMayor && !GovBusy && !EmergencyActive && MinutesError() is null && emergencyReason.Trim().Length > 0;

	private void Declare()
	{
		if ( !CanDeclare ) return;
		int.TryParse( emergencyKind, NumberStyles.None, CultureInfo.InvariantCulture, out var kind );
		Act( "emergency", DrnGovernmentAction.DeclareEmergency, text: emergencyReason.Trim(), number: kind, amount: Whole( emergencyMinutes ) ?? 0 );
	}

	private bool CanEndEmergency( Guid id ) =>
		tab == GovernmentTab && this.IsValid() && !IsDeleting && IsVisible && GovernmentBound && !governmentReviewStale && govLoad == GovLoad.Ready &&
		govToken == Guid.Empty && !GovBusy && gov.IsMayor && EmergencyActive && id != Guid.Empty && gov.EmergencyId == id;

	private void ReviewEmergency( CivicViewer reader, Guid id )
	{
		if ( !ReferenceEquals( reader, governmentAudience ) || !CanEndEmergency( id ) || confirmEndEmergency is not null ) return;
		confirmEndEmergency = new( id );
		Changed();
	}

	private void FinishEmergency( EmergencyReview review, bool end )
	{
		if ( !ReferenceEquals( review, confirmEndEmergency ) ) return;
		confirmEndEmergency = null;
		Changed();
		if ( end && CanEndEmergency( review.Id ) ) Act( "emergency", DrnGovernmentAction.EndEmergency, target: review.Id );
	}

	private bool CanRepeal => gov.IsMayor && govLoad == GovLoad.Ready;

	private void Repeal( string law )
	{
		confirmRepeal = null;
		if ( CanRepeal && !string.IsNullOrEmpty( law ) ) Act( "laws", DrnGovernmentAction.RepealLaw, text: law );
	}

	// ---- permits ----

	private static string PermitDetail( DrnPermitRow p )
	{
		var parts = new List<string> { string.IsNullOrWhiteSpace( p.Issuer ) ? "City Hall" : p.Issuer };
		parts.Add( p.Fee > 0 ? DrnFormat.Money( p.Fee ) : "Free" );
		if ( p.Held ) parts.Add( p.ExpiresUnix > 0 ? $"Expires in {DrnFormat.Duration( p.ExpiresUnix - DateTimeOffset.UtcNow.ToUnixTimeSeconds() )}" : "No expiry" );
		else if ( p.Minutes > 0 ) parts.Add( $"Lasts {DrnFormat.Duration( (long)p.Minutes * 60 )}" );
		return string.Join( " · ", parts );
	}

	private bool PermitReady => tab == PermitsTab && this.IsValid() && !IsDeleting && IsVisible && GovernmentBound && !governmentReviewStale &&
		govLoad == GovLoad.Ready && govToken == Guid.Empty && !GovBusy;

	private static string IssueTerms( DrnPermitRow row )
	{
		var fee = row.Fee > 0 ? $"Holder pays {DrnFormat.Money( row.Fee )}" : "Free";
		var duration = row.Minutes > 0 ? $"Lasts {DrnFormat.Duration( (long)row.Minutes * 60 )}" : "No expiry";
		return $"{row.Name} · {fee} · {duration}";
	}

	private bool CurrentPermit( CivicViewer reader, DrnPermitRow row ) =>
		PermitReady && ReferenceEquals( reader, governmentAudience ) && !string.IsNullOrEmpty( row.Id ) &&
		gov.Permits?.Contains( row ) == true;

	private void ApplyPermit( CivicViewer reader, DrnPermitRow row )
	{
		if ( !CurrentPermit( reader, row ) || row.Held || !row.SelfServiceNow ) return;
		Act( "permits", DrnGovernmentAction.ApplyPermit, text: row.Id, number: row.Minutes, amount: row.Fee );
	}

	/// <summary>Players an issuer can pick: everyone else in the city, by name.</summary>
	private static List<Connection> PermitPlayers() =>
		Connection.All.Where( c => c is { IsActive: true } && c.Id != Guid.Empty && c != Connection.Local )
			.OrderBy( c => c.DisplayName, StringComparer.OrdinalIgnoreCase ).ToList();

	private IReadOnlyList<DrnTabs.Tab> PermitChoices() =>
		(gov.Permits ?? Array.Empty<DrnPermitRow>()).Select( p => new DrnTabs.Tab( p.Id, p.Name ) ).ToList();

	private void ChoosePermitTarget( CivicViewer reader, Connection person, Guid id )
	{
		if ( !PermitReady || !gov.CanIssuePermits || !ReferenceEquals( reader, governmentAudience ) ||
			!PermitPlayers().Any( c => ReferenceEquals( c, person ) && c.Id == id ) ) return;
		permitTarget = person;
		targetId = id;
		targetAccount = permitTarget?.SteamId.Value ?? 0;
		Changed();
	}

	private void ChoosePermit( CivicViewer reader, IReadOnlyList<DrnPermitRow> rows, string id )
	{
		if ( !gov.CanIssuePermits || !CurrentPermit( reader, rows.FirstOrDefault( p => p.Id == id ) ) ) return;
		permitChoice = id;
		Changed();
	}

	private Guid PermitTargetId() =>
		permitTarget is not null && PermitPlayers().Any( c => ReferenceEquals( c, permitTarget ) &&
			c.Id == targetId && c.SteamId.Value == targetAccount ) ? targetId : Guid.Empty;

	private bool CanIssue => PermitReady && gov.CanIssuePermits && PermitTargetId() != Guid.Empty &&
		!string.IsNullOrEmpty( permitChoice ) && gov.Permits?.Any( p => p.Id == permitChoice ) == true;

	private void Issue( CivicViewer reader, DrnPermitRow row, Connection person, Guid id, bool grant )
	{
		if ( !CanIssue || !CurrentPermit( reader, row ) || row.Id != permitChoice ||
			!ReferenceEquals( person, permitTarget ) || id != PermitTargetId() ) return;
		if ( grant ) Act( "issue", DrnGovernmentAction.IssuePermit, id, row.Id, number: row.Minutes, amount: row.Fee );
		else Act( "issue", DrnGovernmentAction.RevokePermit, id, row.Id );
	}

	// ---- state ----

	private DrnPage.Status GovernmentState() => govLoad switch
	{
		GovLoad.Ready => DrnPage.Status.Ready,
		GovLoad.Error => DrnPage.Status.Error,
		_ => DrnPage.Status.Loading,
	};

	private string GovernmentStateTitle() => govLoad == GovLoad.Error ? "City government couldn't load" : "Loading city government…";

	private string GovernmentStateDetail() => govLoad != GovLoad.Error ? null
		: Connected() ? "The server didn't answer." : "You're not connected to the city right now.";
}

/// <summary>The Mayor's pick lists: approved law templates to enact and approved polls to open (Government's
/// RequestMayorChoices, empty for everyone else). Asked after each status reply that says the reader is the Mayor.</summary>
public partial class DrnCityPage
{
	private IReadOnlyList<DrnMayorChoice> enactable = Array.Empty<DrnMayorChoice>(), openable = Array.Empty<DrnMayorChoice>();
	private Guid choicesToken;
	/// <summary>Choice id ("law:id" or "poll:id") waiting for a second press.</summary>
	private string confirmChoice;

	private async System.Threading.Tasks.Task RequestChoicesSoon()
	{
		await GameTask.DelaySeconds( 0.3f );
		if ( !this.IsValid() || IsDeleting || !gov.IsMayor || choicesToken != Guid.Empty || !Connected() ) return;
		choicesToken = Guid.NewGuid();
		AskChoices( choicesToken );
	}

	private void ReceiveChoices( Guid token, IReadOnlyList<DrnMayorChoice> laws, IReadOnlyList<DrnMayorChoice> polls )
	{
		if ( token != choicesToken ) return;
		choicesToken = Guid.Empty;
		enactable = laws ?? Array.Empty<DrnMayorChoice>();
		openable = polls ?? Array.Empty<DrnMayorChoice>();
		Changed();
	}

	private void Enact( string id )
	{
		confirmChoice = null;
		if ( gov.IsMayor && !string.IsNullOrEmpty( id ) ) Act( "choices", DrnGovernmentAction.EnactLaw, text: id );
	}

	private void OpenPoll( string id )
	{
		confirmChoice = null;
		if ( gov.IsMayor && !string.IsNullOrEmpty( id ) ) Act( "choices", DrnGovernmentAction.OpenPoll, text: id );
	}
}
