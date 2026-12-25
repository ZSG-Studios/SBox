using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnCityPage
{
	private enum LoadState { Loading, Ready, Error }
	private enum LawState { Loading, Ready, Error }
	private sealed record LawRow( int Number, string Id, string Text );

	private const string Civic = "civic";
	private const float ReplyTimeout = 6f;
	// The host allows 64 active laws; pages hold GameManager.LawPageSize rows.
	private const int MaxLawPages = 20;

	private LoadState state = LoadState.Loading;
	private CitySummary summary;
	private LawState laws = LawState.Loading;
	private readonly List<LawRow> lawRows = new();
	private Guid summaryToken, lawToken;
	private sealed record CivicViewer( CityOverlay.Audience Session, long Account )
	{
		internal bool Current => Session.IsBound && Session.Local.SteamId.Value == Account;
	}

	private static CivicViewer Viewer() => Connection.Local is { } local && GameManager.Current is { } manager
		? new( new CityOverlay.Audience( manager, local, local.Id ), local.SteamId.Value ) : null;

	private CivicViewer summaryViewer, requestedViewer;
	private int lawPage;
	private RealTimeSince sinceSummary, sinceLaws, sinceClock, sinceReply;
	private bool refreshAsked;
	private int revision;
	private DrnPage page;
#if !SERVER
	private bool subscribed;
#endif

	public DrnCityPage()
	{
		AddClass( "drn-city-page" );
		livePage = this;
		Subscribe( true );
		Reload();
		TakePendingTab();
	}

	public override void OnDeleted()
	{
		base.OnDeleted();
		if ( livePage == this ) livePage = null;
		Subscribe( false );
	}

	public override void Tick()
	{
		base.Tick();
		TakePendingTab();
		if ( standReview is { } pendingStand && !CanStand( pendingStand.Viewer, pendingStand.NominationId ) )
		{
			standReview = null;
			Changed();
		}
		if ( confirmVolunteer && !VolunteerCurrent( volunteerViewer ) ) CancelVolunteer();
		if ( !confirmVolunteer ) volunteerViewer = null;
		TickPlaces();
		TickMap();
		TickBudget();
		TickGovernment();
		if ( state == LoadState.Loading && summaryToken != Guid.Empty && sinceSummary > ReplyTimeout )
		{
			summaryToken = Guid.Empty;
			state = LoadState.Error;
			Changed();
		}
		if ( laws == LawState.Loading && lawToken != Guid.Empty && sinceLaws > ReplyTimeout )
		{
			lawToken = Guid.Empty;
			laws = lawRows.Count > 0 ? LawState.Ready : LawState.Error;
			Changed();
		}
		// Countdowns run from the last reply; redraw once a second so they stay current.
		if ( state == LoadState.Ready && sinceClock > 1f )
		{
			sinceClock = 0;
			// A phase or poll just ended: ask once for the new state, quietly, keeping the page as it is.
			if ( !refreshAsked && summaryToken == Guid.Empty && CountdownEnded() && Connected() )
			{
				refreshAsked = true;
				RequestSummary();
			}
			var clock = SummaryClock;
			if ( clock != summaryClock )
			{
				summaryClock = clock;
				if ( tab == Overview ) Changed();
			}
		}
	}

	private void Reload()
	{
		standReview = null;
		state = LoadState.Loading;
		laws = LawState.Loading;
		lawRows.Clear();
		lawToken = Guid.Empty;
		RequestSummary();
		Changed();
	}

	private void RequestSummary()
	{
		if ( !Connected() ) { state = LoadState.Error; return; }
		requestedViewer = Viewer();
		summaryToken = Guid.NewGuid();
		sinceSummary = 0;
		RequestCitySummary( summaryToken );
	}

	private void ReceiveSummary( Guid token, CitySummary reply )
	{
#if !SERVER
		if ( DevHeld ) return;
#endif
		if ( token == Guid.Empty || token != summaryToken ) return;
		summaryToken = Guid.Empty;
#if !SERVER
		if ( DevSummaryOn ) reply = devSummary.Value;
#endif
		standReview = null;
		summaryViewer = requestedViewer;
		summary = reply;
		state = LoadState.Ready;
		sinceClock = 0;
		sinceReply = 0;
		summaryClock = SummaryClock;
		refreshAsked = false;
		// Laws follow the summary, so the two requests never share the host's pacing window.
		if ( reply.LawEnabled ) _ = NextLawPage( 1 );
		else laws = LawState.Ready;
		// The Mayor's Repeal on law rows needs the government status; ask once, after the law pages.
		if ( govLoad == GovLoad.NotRead ) _ = RequestGovernmentSoon();
		Changed();
	}

	private void RequestLaws( int page )
	{
		lawPage = page;
		lawToken = Guid.NewGuid();
		sinceLaws = 0;
		RequestLawPage( page, lawToken );
	}

	private void ReceiveLaws( Guid token, int page, bool hasNext, string payload )
	{
		if ( token != lawToken || page != lawPage ) return;
		lawToken = Guid.Empty;
		foreach ( var line in (payload ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.Split( '\t' );
			if ( parts.Length < 3 || string.IsNullOrWhiteSpace( parts[2] ) || lawRows.Any( row => row.Id == parts[1] ) ) continue;
			int.TryParse( parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number );
			lawRows.Add( new LawRow( number, parts[1], parts[2].Trim() ) );
		}
		if ( hasNext && page < MaxLawPages )
		{
			_ = NextLawPage( page + 1 );
			return;
		}
		laws = LawState.Ready;
		Changed();
	}

	/// <summary>The host paces these reads at 0.25 s, so each request waits a moment first.</summary>
	private async System.Threading.Tasks.Task NextLawPage( int page )
	{
		await GameTask.DelaySeconds( 0.3f );
		if ( !this.IsValid() || IsDeleting || laws != LawState.Loading || lawToken != Guid.Empty ) return;
		RequestLaws( page );
	}

	private void OpenBallot()
	{
		// The ballot opens as its own panel, which needs the menu closed first.
		if ( !Connected() ) { Note( Civic, false ); return; }
		DrnMenu.Toggle();
		_ = OpenBallotAfterClose();
	}

	// The ballot only opens over an idle screen, so ask for it once the menu has gone (a few frames).
	private static async System.Threading.Tasks.Task OpenBallotAfterClose()
	{
		await GameTask.DelaySeconds( 0.15f );
		GameManager.OpenBallot();
	}

	private sealed record StandReview( CivicViewer Viewer, Guid NominationId );
	private StandReview standReview;

	private bool NominationsOpen => state == LoadState.Ready && summary.NominationId != Guid.Empty &&
		summary.VotingEnabled && summary.Phase == CityElectionPhase.Nominations && PhaseLeft > 0 &&
		summaryViewer?.Current == true;

	private bool CanStand( CivicViewer viewer, Guid reviewed ) =>
		this.IsValid() && !IsDeleting && IsVisible && tab == Overview && Connected() &&
		ReferenceEquals( viewer, summaryViewer ) && NominationsOpen && reviewed == summary.NominationId;

	private void ReviewStand( CivicViewer viewer, Guid displayed )
	{
		if ( standReview != null || !CanStand( viewer, displayed ) ) return;
		standReview = new( viewer, displayed );
		Changed();
	}

	private void FinishStand( StandReview shown, bool accept )
	{
		if ( shown == null || !ReferenceEquals( shown, standReview ) ) return;
		standReview = null;
		var reviewed = shown.NominationId;
		if ( !accept || !CanStand( shown.Viewer, reviewed ) ) { Changed(); return; }
		GameManager.StandForReviewedElection( reviewed );
		Note( Civic, true );
	}

	// Bind each inline prompt to one visit and audience, including callbacks retained after Cancel.
	private CivicViewer volunteerViewer;

	private bool VolunteerCurrent( CivicViewer viewer ) =>
		this.IsValid() && !IsDeleting && IsVisible && tab == NoticesTab && Connected() && viewer?.Current == true;

	private void ReviewVolunteer( CivicViewer viewer )
	{
		if ( confirmVolunteer || !VolunteerCurrent( viewer ) ) return;
		volunteerViewer = Viewer();
		AskVolunteer();
	}

	private void FinishVolunteer( CivicViewer shown, bool accept )
	{
		if ( !confirmVolunteer || !ReferenceEquals( shown, volunteerViewer ) ) return;
		volunteerViewer = null;
		if ( accept && VolunteerCurrent( shown ) ) ConfirmVolunteer();
		else CancelVolunteer();
	}

	private static bool Connected() =>
		Networking.IsActive && Connection.Local is { IsActive: true } local && local.Id != Guid.Empty;

	// The structured replies and the civic and notice APIs exist only in client builds; the server build keeps
	// the members so the markup compiles.
#if SERVER
	private void Subscribe( bool on ) { }
	private static void RequestCitySummary( Guid token ) { }
	private static void RequestLawPage( int page, Guid token ) { }
	private void ReadPollResult() { }
	private void ReadBulletin() { }
	private void ReadEvent() { }
	private static void AskDirectory( Guid token ) { }
	private static void AskBudget( Guid token ) { }
	private static void SendBudget( int tax, DrnCityBudgetLine[] lines, Guid token ) { }
	private static void AskBudgetLog( Guid token ) { }
	private static void AskPay( Guid token ) { }
	private static void SendDismiss( string business, Guid token ) { }
	private static void SendAppoint( string business, long player, Guid token ) { }
	private static void AskGovernment( Guid token ) { }
	private static void AskChoices( Guid token ) { }
	private static void SendGovernment( DrnGovernmentAction action, Guid target, string text, int number, int amount, Guid token ) { }
#else
	private void Subscribe( bool on )
	{
		if ( on == subscribed ) return;
		subscribed = on;
		if ( on )
		{
			GameManager.CitySummaryReply += ReceiveSummary;
			GameManager.LawPageReply += ReceiveLaws;
			GameManager.BusinessDirectoryReply += ReceivePlaces;
			GameManager.CityBudgetReply += ReceiveBudget;
			GameManager.BusinessResultReply += ReceiveBusinessResult;
			GameManager.CityBudgetLogReply += ReceiveBudgetLog;
			GameManager.CityPayReply += ReceivePay;
			GameManager.GovernmentStatusReply += ReceiveGovernment;
			GameManager.GovernmentResultReply += ReceiveGovernmentResult;
			GameManager.MayorChoicesReply += ReceiveChoices;
			GameManager.EmsCallsChanged += CallsChanged;
		}
		else
		{
			GameManager.CitySummaryReply -= ReceiveSummary;
			GameManager.LawPageReply -= ReceiveLaws;
			GameManager.BusinessDirectoryReply -= ReceivePlaces;
			GameManager.CityBudgetReply -= ReceiveBudget;
			GameManager.BusinessResultReply -= ReceiveBusinessResult;
			GameManager.CityBudgetLogReply -= ReceiveBudgetLog;
			GameManager.CityPayReply -= ReceivePay;
			GameManager.GovernmentStatusReply -= ReceiveGovernment;
			GameManager.GovernmentResultReply -= ReceiveGovernmentResult;
			GameManager.MayorChoicesReply -= ReceiveChoices;
			GameManager.EmsCallsChanged -= CallsChanged;
		}
	}

	private static void RequestCitySummary( Guid token ) => GameManager.ReadCitySummary( token );
	private static void RequestLawPage( int page, Guid token ) => GameManager.ReadLawPage( page, token );
	private void ReadPollResult() => Note( Civic, DarkRPNext.Api.CivicActions.TryRequestPollResult() );
	private void ReadBulletin() => Note( BoardCard, DarkRPNext.Api.CityGuide.TryRequestBulletin( false ) );
	private void ReadEvent() => Note( EventCard, DarkRPNext.Api.CityGuide.TryRequestCityEvent( false ) );
	private static void AskDirectory( Guid token ) => GameManager.RequestBusinessDirectory( token );
	private static void AskBudget( Guid token ) => GameManager.RequestCityBudget( token );
	private static void SendBudget( int tax, DrnCityBudgetLine[] lines, Guid token ) => GameManager.RequestCityBudgetChange( tax, lines, token );
	private static void AskBudgetLog( Guid token ) => GameManager.RequestCityBudgetLog( token );
	private static void AskPay( Guid token ) => GameManager.RequestCityPay( token );
	private static void SendDismiss( string business, Guid token ) => GameManager.RequestCityDismiss( business, token );
	private static void SendAppoint( string business, long player, Guid token ) => GameManager.RequestCityAppoint( business, player, token );
	private static void AskGovernment( Guid token ) => GameManager.RequestGovernmentStatus( token );
	private static void AskChoices( Guid token ) => GameManager.RequestMayorChoices( token );
	private static void SendGovernment( DrnGovernmentAction action, Guid target, string text, int number, int amount, Guid token ) =>
		GameManager.RequestGovernmentAction( action, target, text, number, amount, token );
#endif

	/// <summary>One notification per card: where the answer will appear, or why nothing was sent.</summary>
	private void Note( string card, bool sent )
	{
		DrnNotify.Show( sent ? DrnNotifyKind.Success : DrnNotifyKind.Error, sent
			? PrivateReplies.WithReplyKeys( "Sent. The answer arrives in your messages (F6)." )
			: "Not sent. You're not connected to the city right now.", key: $"city-{card}" );
		Changed();
	}

	// Each tab has its own load: the summary feeds Overview, the directory Places, the budget Budget. Notices works
	// without any of them, even offline.
	private DrnPage.Status PageState() => tab switch
	{
		PlacesTab or MapTab => PlacesState(),
		GovernmentTab or PermitsTab => GovernmentState(),
		BudgetTab => BudgetState(),
		NoticesTab => DrnPage.Status.Ready,
		_ => state switch
		{
			LoadState.Loading => DrnPage.Status.Loading,
			LoadState.Error => DrnPage.Status.Error,
			_ => DrnPage.Status.Ready,
		},
	};

	private string StateTitle() => tab switch
	{
		PlacesTab or MapTab => PlacesStateTitle(),
		GovernmentTab or PermitsTab => GovernmentStateTitle(),
		BudgetTab => BudgetStateTitle(),
		_ => null,
	};

	private string StateDetail() => tab switch
	{
		PlacesTab or MapTab => PlacesStateDetail(),
		GovernmentTab or PermitsTab => GovernmentStateDetail(),
		BudgetTab => BudgetStateDetail(),
		_ => state == LoadState.Error ? "The server didn't answer." : null,
	};

	private void RetryTab()
	{
		if ( tab is PlacesTab or MapTab ) RequestPlaces( false );
		else if ( tab is GovernmentTab or PermitsTab ) RequestGovernment( false );
		else if ( tab == BudgetTab ) RequestBudget();
		else Reload();
	}

	private string Subtitle() => tab switch
	{
		PlacesTab => "Every business and who's serving there.",
		MapTab => "Places, your party and you, seen from above.",
		GovernmentTab => "The Mayor, emergencies and announcements.",
		PermitsTab => "Permits you hold and can apply for.",
		BudgetTab => "The treasury, sales tax and public funding.",
		_ => "Laws, elections and notices.",
	};

	// The reply gives seconds left at that moment; count down from it.
	private (long Phase, long Poll) summaryClock;
	private (long Phase, long Poll) SummaryClock => (
		summary.Phase == CityElectionPhase.None ? 0L : PhaseLeft,
		string.IsNullOrWhiteSpace( summary.PollQuestion ) ? 0L : PollLeft );

	private long PhaseLeft => Math.Max( 0L, summary.PhaseSecondsLeft - (long)(float)sinceReply );
	private long PollLeft => Math.Max( 0L, summary.PollSecondsLeft - (long)(float)sinceReply );

	private bool CountdownEnded() =>
		(summary.Phase != CityElectionPhase.None && summary.PhaseSecondsLeft > 0 && PhaseLeft == 0) ||
		(!string.IsNullOrWhiteSpace( summary.PollQuestion ) && summary.PollSecondsLeft > 0 && PollLeft == 0);

	private bool PollOpen => !string.IsNullOrWhiteSpace( summary.PollQuestion ) && PollLeft > 0;

	// The Mayor ballot is not an advisory poll: the summary reports it as the Voting phase only.
	private bool ElectionBallotOpen => summary.VotingEnabled && summary.Phase == CityElectionPhase.Voting && PhaseLeft > 0;

	private string RepresentativeValue() =>
		!summary.VotingEnabled ? "None" :
		summary.Phase == CityElectionPhase.Term && !string.IsNullOrWhiteSpace( summary.Representative ) ? summary.Representative :
		summary.Phase == CityElectionPhase.Term ? "Offline" : "Vacant";

	private string PhaseValue() => summary.Phase switch
	{
		CityElectionPhase.Nominations => "Nominations",
		CityElectionPhase.Voting => "Voting",
		CityElectionPhase.Term => "In office",
		_ => summary.VotingEnabled ? "No election" : "Off",
	};

	private string PhaseLabel() => summary.Phase != CityElectionPhase.None && PhaseLeft > 0
		? $"{DrnFormat.Duration( PhaseLeft )} left"
		: "Election";

	private string LawCountValue() => summary.LawEnabled ? DrnFormat.Number( summary.ActiveLaws ) : "Off";

	private string PollTitle() => PollOpen ? summary.PollQuestion : "No open poll";

	private string PollDetail() => PollOpen ? $"Closes in {DrnFormat.Duration( PollLeft )}" : null;

	private string ElectionDetail() => summary.Phase switch
	{
		CityElectionPhase.Nominations => $"Nominations close in {DrnFormat.Duration( PhaseLeft )}",
		CityElectionPhase.Voting => $"Voting closes in {DrnFormat.Duration( PhaseLeft )}",
		CityElectionPhase.Term => $"Next election in {DrnFormat.Duration( PhaseLeft )}",
		_ => "None scheduled",
	};

	private string LawsStateTitle() => laws switch
	{
		LawState.Loading => "Loading laws…",
		LawState.Error => "Laws didn't load",
		_ => "No laws in force",
	};

	private string LawsStateDetail() => laws == LawState.Error ? "The server didn't answer." : null;

	private void Changed()
	{
		revision++;
		StateHasChanged();
	}

	protected override int BuildHash() => HashCode.Combine( revision, state, laws, lawRows.Count, tab, placesLoad, budgetLoad, govLoad );
}
