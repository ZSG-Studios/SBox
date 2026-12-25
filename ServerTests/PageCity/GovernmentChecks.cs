// U4-18: Government and Permits tabs: Mayor, emergency, announcements, permits, polls and proposals, demotion vote.
namespace DarkRPNext.Client;

public partial class DrnCityPage
{
	private static DrnGovernmentStatus Status( bool mayor = false, DrnEmergencyKind emergency = DrnEmergencyKind.None, Guid id = default,
		bool issuer = false, DrnPermitRow[] permits = null, DrnDemotionVote? demotion = null, long holder = 5, string name = "Sam", int term = 600 ) =>
		new( holder, name, term, emergency, emergency == DrnEmergencyKind.None ? "" : "Flood", emergency == DrnEmergencyKind.None ? 0 : 120,
			0, "", mayor, false, issuer, 0, 0, permits ?? [], [], null, demotion, id );

	private static DrnCityPage Government( string at, DrnGovernmentStatus status )
	{
		var page = Fresh();
		page.SelectTab( at );
		page.ReceiveGovernment( page.govToken, status );
		GameTask.Pump();
		Sent.All.Clear();
		return page;
	}

	private void Result( DrnGovernmentRefusal refusal, string message = "" ) => ReceiveGovernmentResult( govActionToken, govActionKind, refusal, message );

	internal static void CheckGovernment( Action<bool, string> check )
	{
		var page = Fresh();
		page.SelectTab( GovernmentTab );
		check( page.PageState() == DrnPage.Status.Loading && Sent.Count( "gov" ) == 1, "Government reads the status" );
		page.ReceiveGovernment( Guid.NewGuid(), Status() );
		check( page.PageState() == DrnPage.Status.Loading, "an unasked status is ignored before the first answer" );
		page.Step( 7 );
		check( page.PageState() == DrnPage.Status.Error && page.StateTitle() == "City government didn't load", "no answer shows the error" );
		page.RetryTab();
		page.ReceiveGovernment( page.govToken, Status( holder: 0, name: "", term: 0 ) );
		check( page.PageState() == DrnPage.Status.Ready && page.MayorTitle() == "No Mayor in office"
			&& page.MayorDetail() == "The default budget and laws apply", "no Mayor" );
		page.ReceiveGovernment( Guid.NewGuid(), Status() );
		check( page.MayorTitle() == "Sam" && page.MayorDetail() == "Term ends in 10 min", "a pushed status updates a loaded page" );
		page.Step( 60 );
		check( page.MayorDetail() == "Term ends in 9 min", "the term counts down" );

		// A reader who is not the Mayor can act on nothing.
		page = Government( GovernmentTab, Status() );
		page.announceDraft = "Hello";
		page.emergencyReason = "Flood";
		page.Announce();
		page.Declare();
		page.Enact( "a.b" );
		page.OpenPoll( "a.b" );
		page.Repeal( "law.a" );
		check( Sent.Count( "act" ) == 0, "only the Mayor gets the controls" );

		// Announcement.
		page = Government( GovernmentTab, Status( mayor: true ) );
		page.announceDraft = "   ";
		check( !page.CanAnnounce, "a blank announcement can't be sent" );
		page.announceDraft = "  Market at noon  ";
		page.Announce();
		page.Announce();
		check( Sent.Count( "act" ) == 1 && (string)Sent.Last( "act" )[2] == "Market at noon" && page.Waiting( "announce" ), "one announcement, trimmed, waiting" );
		page.Result( DrnGovernmentRefusal.Cooldown );
		check( DrnNotify.Shown[^1].Title == "Wait a moment before doing that again." && DrnNotify.Shown[^1].Kind == DrnNotifyKind.Warning
			&& page.announceDraft.Length > 0, "a refusal keeps the draft and shows why" );
		page.Announce();
		page.Result( DrnGovernmentRefusal.None );
		check( page.announceDraft == "" && DrnNotify.Shown[^1].Title == "Done." && Sent.Count( "gov" ) == 1, "success clears the draft and reads again" );
		page.announceDraft = "Again";
		page.Announce();
		page.Step( 7 );
		check( !page.GovBusy && DrnNotify.Shown[^1].Title == "The server didn't answer. Nothing changed.", "a silent host releases the button" );

		// Emergency: declare, and end after confirming.
		page = Government( GovernmentTab, Status( mayor: true ) );
		page.emergencyReason = "Flood";
		foreach ( var bad in new[] { "0", "241", "ten", "" } ) { page.emergencyMinutes = bad; check( !page.CanDeclare, "minutes refused: " + bad ); }
		page.emergencyMinutes = "15";
		page.emergencyKind = ((byte)DrnEmergencyKind.Curfew).ToString();
		page.Declare();
		var act = Sent.Last( "act" );
		check( (DrnGovernmentAction)act[0] == DrnGovernmentAction.DeclareEmergency && (int)act[3] == (int)DrnEmergencyKind.Curfew && (int)act[4] == 15, "declares the chosen kind and time" );
		var id = Guid.NewGuid();
		page = Government( GovernmentTab, Status( mayor: true, emergency: DrnEmergencyKind.Lockdown, id: id ) );
		check( page.EmergencyTitle() == "Lockdown" && page.EmergencyDetail() == "Flood · Ends in 2 min" && !page.CanDeclare, "an active emergency shows and blocks a second" );
		var reader = page.governmentAudience;
		page.ReviewEmergency( reader, Guid.NewGuid() );
		check( page.confirmEndEmergency == null, "End for another emergency does nothing" );
		page.ReviewEmergency( reader, id );
		var review = page.confirmEndEmergency;
		check( review != null && Sent.Count( "act" ) == 0, "End asks to confirm" );
		page.FinishEmergency( review, true );
		check( Sent.Count( "act" ) == 1 && (Guid)Sent.Last( "act" )[1] == id, "Confirm ends that emergency" );
		page = Government( GovernmentTab, Status( mayor: true, emergency: DrnEmergencyKind.Lockdown, id: id ) );
		page.ReviewEmergency( page.governmentAudience, id );
		review = page.confirmEndEmergency;
		page.ReceiveGovernment( Guid.NewGuid(), Status( mayor: true, emergency: DrnEmergencyKind.Curfew, id: Guid.NewGuid() ) );
		page.FinishEmergency( review, true );
		check( Sent.Count( "act" ) == 0, "a replaced emergency cannot be ended by an old confirmation" );

		// Proposals: approved law templates and polls.
		page = Government( GovernmentTab, Status( mayor: true ) );
		page.RetryTab();
		page.ReceiveGovernment( page.govToken, Status( mayor: true ) );
		GameTask.Pump();
		page.ReceiveChoices( page.choicesToken, [new( "city.quiet", "Quiet hours" )], [new( "city.park", "A park?" )] );
		check( page.enactable.Count == 1 && page.openable.Count == 1, "the Mayor gets the approved laws and polls" );
		Sent.All.Clear();
		page.Enact( "city.quiet" );
		check( (DrnGovernmentAction)Sent.Last( "act" )[0] == DrnGovernmentAction.EnactLaw && (string)Sent.Last( "act" )[2] == "city.quiet", "Enact sends the chosen law" );
		page.Result( DrnGovernmentRefusal.None );
		page.OpenPoll( "city.park" );
		check( (DrnGovernmentAction)Sent.Last( "act" )[0] == DrnGovernmentAction.OpenPoll, "Open poll sends the chosen proposal" );
		page.Result( DrnGovernmentRefusal.Busy );
		check( DrnNotify.Shown[^1].Title == "Another vote or election is already running.", "a refused poll says why" );
		page.Repeal( "law.a" );
		check( (DrnGovernmentAction)Sent.Last( "act" )[0] == DrnGovernmentAction.RepealLaw, "the Mayor repeals a law" );
		page.ReceiveGovernment( Guid.NewGuid(), Status() );
		check( page.enactable.Count == 0 && page.openable.Count == 0, "losing office clears the lists" );

		// Permits.
		var licence = new DrnPermitRow( "city.gun", "Gun licence", "Police", 500, 60, false, 0, true );
		var held = new DrnPermitRow( "city.build", "Build permit", "", 0, 0, true, 0, true );
		page = Government( PermitsTab, Status( permits: [licence, held] ) );
		check( PermitDetail( licence ) == "Police · $500 · Lasts 1 h" && PermitDetail( held ) == "City Hall · Free · No expiry", "permit terms read plainly" );
		page.ApplyPermit( page.governmentAudience, held );
		check( Sent.Count( "act" ) == 0, "a held permit can't be applied for" );
		page.ApplyPermit( page.governmentAudience, licence );
		act = Sent.Last( "act" );
		check( (string)act[2] == "city.gun" && (int)act[3] == 60 && (int)act[4] == 500, "Apply sends the reviewed terms" );
		page.Result( DrnGovernmentRefusal.InvalidInput, "The fee changed." );
		check( DrnNotify.Shown[^1].Title == "The fee changed." && page.governmentReviewStale, "changed terms show the host's reason" );
		page.ApplyPermit( page.governmentAudience, licence );
		check( Sent.Count( "act" ) == 1, "stale terms can't be sent again before a fresh read" );
		page.RefreshGovernmentReview( page.governmentAudience );
		page.ReceiveGovernment( page.govToken, Status( permits: [licence with { Fee = 600 }, held] ) );
		page.ApplyPermit( page.governmentAudience, licence );
		check( Sent.Count( "act" ) == 1, "the old row is refused after the refresh" );
		page.ApplyPermit( page.governmentAudience, licence with { Fee = 600 } );
		check( Sent.Count( "act" ) == 2 && (int)Sent.Last( "act" )[4] == 600, "the new terms can be applied for" );

		// Issuing and revoking.
		page = Government( PermitsTab, Status( issuer: true, permits: [licence] ) );
		var other = new Connection { SteamId = new( 300 ), DisplayName = "Alex" };
		Connection.All.Add( other );
		check( PermitPlayers().Single() == other && !page.CanIssue, "the issuer picks among other players" );
		var reading = page.governmentAudience;
		page.ChoosePermit( reading, page.gov.Permits, "city.gun" );
		page.ChoosePermitTarget( reading, other, other.Id );
		check( page.CanIssue && IssueTerms( licence ) == "Gun licence · Holder pays $500 · Lasts 1 h", "a permit and a player enable Issue, terms shown" );
		page.Issue( reading, licence, other, other.Id, true );
		check( (DrnGovernmentAction)Sent.Last( "act" )[0] == DrnGovernmentAction.IssuePermit && (Guid)Sent.Last( "act" )[1] == other.Id, "Issue names that player" );
		page.Result( DrnGovernmentRefusal.None );
		page.ReceiveGovernment( page.govToken, Status( issuer: true, permits: [licence] ) );
		page.Issue( reading, licence, other, other.Id, false );
		check( (DrnGovernmentAction)Sent.Last( "act" )[0] == DrnGovernmentAction.RevokePermit, "Revoke names that player" );
		page.Result( DrnGovernmentRefusal.None );
		page.ReceiveGovernment( page.govToken, Status( issuer: true, permits: [licence] ) );
		Sent.All.Clear();
		Connection.All.Remove( other );
		page.Issue( reading, licence, other, other.Id, true );
		check( Sent.Count( "act" ) == 0 && !page.CanIssue, "a player who left can't be issued a permit" );

		// A different player on this screen never sees the previous one's holdings.
		page = Government( PermitsTab, Status( permits: [held] ) );
		Connection.Local = new() { SteamId = new( 200 ), DisplayName = "Other" };
		page.Tick();
		check( page.gov.Permits == null && page.PageState() == DrnPage.Status.Loading && Sent.Count( "gov" ) == 1, "a new reader starts from a fresh read" );

		// Demotion vote.
		var vote = new DrnDemotionVote( 9, "Kim", "Police", "", "Sam", 90, 2, 1, 4, -1 );
		page = Government( GovernmentTab, Status( demotion: vote ) );
		check( page.Demotion != null && DemotionTitle( vote ) == "Demote Kim from Police?" && page.DemotionDetail( vote ) == "Started by Sam · 1 min 30 s left"
			&& DemotionTally( vote ) == "Yes 2 · No 1 · 4 votes needed" && DemotionMine( vote ) == null, "the running vote reads plainly" );
		check( DemotionMine( vote with { MyVote = 1 } ) == "You voted yes." && DemotionMine( vote with { MyVote = 2 } ).Contains( "about you" ), "own vote and target wording" );
		page.VoteDemotion( false );
		check( (DrnGovernmentAction)Sent.Last( "act" )[0] == DrnGovernmentAction.DemoteVote && (int)Sent.Last( "act" )[3] == 0, "No sends a no ballot" );
	}
}
