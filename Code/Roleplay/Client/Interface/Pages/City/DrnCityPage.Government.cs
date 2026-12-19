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
	private bool confirmEndEmergency;
	private string permitTarget, permitChoice;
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

	private void RequestGovernment( bool quiet )
	{
		if ( !Connected() ) { if ( !quiet ) govLoad = GovLoad.Error; Changed(); return; }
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
		if ( token != govToken && govLoad != GovLoad.Ready ) return;
		if ( token == govToken ) govToken = Guid.Empty;
		gov = status;
		govLoad = GovLoad.Ready;
		sinceGovReply = 0;
		if ( gov.Emergency == DrnEmergencyKind.None ) confirmEndEmergency = false;
		if ( gov.Demotion is null ) govNotes.Remove( DemoteCard );
		if ( gov.IsMayor ) _ = RequestChoicesSoon();
		else { enactable = Array.Empty<DrnMayorChoice>(); openable = Array.Empty<DrnMayorChoice>(); }
		if ( permitChoice is not null && !(gov.Permits ?? Array.Empty<DrnPermitRow>()).Any( p => p.Id == permitChoice ) ) permitChoice = null;
		Changed();
	}

	private void TickGovernment()
	{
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
		if ( tab is (GovernmentTab or PermitsTab) && govLoad == GovLoad.Ready && sinceGovClock > 1f ) { sinceGovClock = 0; Changed(); }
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
		if ( request == Guid.Empty || request != govActionToken ) return;
		govActionToken = Guid.Empty;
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

	private void EndEmergency()
	{
		confirmEndEmergency = false;
		if ( gov.IsMayor && EmergencyActive ) Act( "emergency", DrnGovernmentAction.EndEmergency );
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

	private void ApplyPermit( string id ) => Act( "permits", DrnGovernmentAction.ApplyPermit, text: id );

	/// <summary>Players an issuer can pick: everyone else in the city, by name.</summary>
	private static List<Connection> PermitPlayers() =>
		Connection.All.Where( c => c is { IsActive: true } && c.Id != Guid.Empty && c != Connection.Local )
			.OrderBy( c => c.DisplayName, StringComparer.OrdinalIgnoreCase ).ToList();

	private IReadOnlyList<DrnTabs.Tab> PermitChoices() =>
		(gov.Permits ?? Array.Empty<DrnPermitRow>()).Select( p => new DrnTabs.Tab( p.Id, p.Name ) ).ToList();

	private void ChoosePermitTarget( Guid id ) { permitTarget = id.ToString(); Changed(); }

	private void ChoosePermit( string id ) { permitChoice = id; Changed(); }

	private Guid PermitTargetId() =>
		Guid.TryParse( permitTarget, out var id ) && PermitPlayers().Any( c => c.Id == id ) ? id : Guid.Empty;

	private bool CanIssue => gov.CanIssuePermits && !GovBusy && PermitTargetId() != Guid.Empty && !string.IsNullOrEmpty( permitChoice );

	private void Issue( bool grant )
	{
		if ( CanIssue ) Act( "issue", grant ? DrnGovernmentAction.IssuePermit : DrnGovernmentAction.RevokePermit, PermitTargetId(), permitChoice );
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
