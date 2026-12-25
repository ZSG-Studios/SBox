#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Editor dev session stand-in for the report host (only used through <see cref="DrnReportLink"/> while
/// <see cref="DrnDevSession.Active"/>). Keeps throwaway reports in memory so the whole flow can be seen in editor
/// play: a player files a report, sees it under My reports, answers staff, withdraws; staff see the queue, claim,
/// ask the reporter, renew, release and resolve. You are both the player and staff. Replies use the host's English
/// text formats so the pages parse them exactly as they do on a server. Nothing is saved or sent anywhere.
/// <c>rp_dev_reports_reset</c> clears and reseeds it.
/// </summary>
internal sealed class DrnReportsDev
{
	internal enum State { Waiting, Claimed, Resolved, Withdrawn }

	internal sealed class Report
	{
		public Guid Id;
		public long Reporter, Target;
		public string Reason;
		public double Filed;
		public State State;
		/// <summary>Claimed by you (the staff side of this session); false with <see cref="State.Claimed"/> means another staff member.</summary>
		public bool Mine;
		public bool Help;
		public bool DetailsAsked;
		public bool Renewed;
		public double ClaimUntil;
		public string Clarification;
		public bool Invited;
		public readonly List<(string Label, double At)> Trail = new();
	}

	private static DrnReportsDev store;
	internal static DrnReportsDev Store => store ??= new DrnReportsDev();

	[ConCmd( "rp_dev_reports_reset", Help = "Editor dev session: clear the sample reports and seed new ones." )]
	public static void Reset()
	{
		if ( !DrnDevSession.Active ) return;
		store = null;
		Log.Info( "Dev reports reseeded." );
	}

	internal const int ClaimSeconds = 600;
	internal const int ClaimLimit = 3;
	internal const int Slots = 3;

	private readonly List<Report> reports = new();
	private double nextReport;

	private static double Now => RealTime.NowDouble;
	private static long Self => Connection.Local?.SteamId.Value ?? 0;

	private DrnReportsDev()
	{
		// Two strangers' reports wait in the queue, one needs help, one is with another staff member, and you have one open.
		var a = 76561190000000001L;
		Seed( a + 2, a + 3, "Random killing: shot me at the bank without any roleplay", 340, State.Waiting );
		Seed( a + 4, a + 1, "Prop blocking the hospital door", 95, State.Waiting ).Help = true;
		var other = Seed( a + 5, a + 6, "Scamming in the car lot", 800, State.Claimed );
		other.Mine = false;
		other.ClaimUntil = Now + 420;
		other.Invited = true;
		if ( Self > 0 ) Seed( Self, a + 7, "Spamming the radio", 120, State.Waiting );
	}

	private Report Seed( long reporter, long target, string reason, double age, State state )
	{
		var r = new Report { Id = Guid.NewGuid(), Reporter = reporter, Target = target, Reason = reason, Filed = Now - age, State = state };
		r.Trail.Add( ("Filed", r.Filed) );
		if ( state == State.Claimed ) r.Trail.Add( ("Claimed", Now - age / 2) );
		reports.Add( r );
		return r;
	}

	private Report Find( string id ) =>
		Guid.TryParseExact( id ?? "", "N", out var key ) ? reports.FirstOrDefault( r => r.Id == key ) : null;

	private static string[] Page( IEnumerable<Report> rows, int page ) =>
		rows.OrderBy( r => r.Filed ).Skip( (Math.Max( page, 1 ) - 1) * 3 ).Take( 3 ).Select( r => r.Id.ToString( "N" ) )
			.Concat( Enumerable.Repeat( "", 3 ) ).Take( 3 ).ToArray();

	private IEnumerable<Report> Own => reports.Where( r => r.Reporter == Self && Self > 0 );
	private IEnumerable<Report> Open => reports.Where( r => r.State is State.Waiting or State.Claimed );

	// Player side --------------------------------------------------------------

	internal string OwnTitles( string ids ) => string.Join( "\n", (ids ?? "").Split( ',' ).Select( Find )
		.Where( r => r != null && r.Reporter == Self )
		.Select( r => $"{r.Id:N}\t{(long)Math.Max( 0, Now - r.Filed )}\t{r.Reason}\t{PlayerName( r.Target )}" ) );

	internal (int Waiting, int WithStaff) OwnCounts() =>
		(Own.Count( r => r.State == State.Waiting ), Own.Count( r => r.State == State.Claimed ));

	internal (bool Enabled, int Slots, int Wait) OwnRoom()
	{
		var used = Own.Count( r => r.State is State.Waiting or State.Claimed );
		var wait = nextReport > Now ? (int)Math.Ceiling( nextReport - Now ) : 0;
		return (true, Math.Max( 0, Slots - used ), wait);
	}

	/// <summary>The host's answer to a report draft: accepted, and the reply line.</summary>
	internal (bool Accepted, string Message) Submit( string target, string text )
	{
		if ( !long.TryParse( target, out var account ) || account <= 0 || account == Self || string.IsNullOrWhiteSpace( text ) || text.Length > 240 )
			return (false, "Check the other player's active SteamID64 and enter 1–240 plain text characters.");
		if ( nextReport > Now )
		{
			var wait = (int)Math.Ceiling( nextReport - Now );
			return (false, wait == 1 ? "Wait 1 second between reports." : $"Wait {wait} seconds between reports.");
		}
		var existing = Own.FirstOrDefault( r => r.Target == account && r.State is State.Waiting or State.Claimed );
		if ( existing != null ) return (false, $"You already have an open report for this player. Existing receipt: {existing.Id:N}");
		if ( OwnRoom().Slots <= 0 ) return (false, "Report limit reached. Try again later.");
		var r = Seed( Self, account, text.Trim(), 0, State.Waiting );
		nextReport = Now + 10;
		return (true, $"Report received. ID {r.Id:N}");
	}

	internal string[] OwnChoices( int page ) => Page( Own.Where( r => r.State is State.Waiting or State.Claimed ), page );
	internal string[] OwnDetails( int page ) => Page( Own.Where( r => r.State == State.Claimed && r.DetailsAsked && r.Clarification == null ), page );
	internal string[] OwnRetained( int page, bool withdrawn ) => Page( Own.Where( r => r.State == (withdrawn ? State.Withdrawn : State.Resolved) ), page );

	/// <summary>Your report's progress text, and whether you may withdraw it.</summary>
	internal (string Text, bool CanWithdraw) OwnProgress( string id )
	{
		if ( Find( id ) is not { } r || r.Reporter != Self ) return ("Report unavailable.", false);
		var lines = new List<string>
		{
			r.State switch
			{
				State.Waiting => "Waiting for staff",
				State.Claimed => "A staff member is looking at it",
				State.Resolved => "Resolved",
				_ => "Withdrawn"
			},
			$"About {PlayerName( r.Target )}",
			$"Reason: {r.Reason}",
			$"Filed {Ago( r.Filed )}"
		};
		if ( r.DetailsAsked && r.Clarification == null ) lines.Add( "Staff asked for more details." );
		if ( r.Clarification != null ) lines.Add( $"Your answer: {r.Clarification}" );
		return (string.Join( "\n", lines ), r.State is State.Waiting or State.Claimed);
	}

	internal bool Withdraw( string id )
	{
		if ( Find( id ) is not { } r || r.Reporter != Self || r.State is not (State.Waiting or State.Claimed) ) return false;
		r.State = State.Withdrawn;
		r.Mine = false;
		r.Trail.Add( ("Withdrawn", Now) );
		return true;
	}

	internal bool Clarify( string id, string text )
	{
		if ( Find( id ) is not { } r || r.Reporter != Self || !r.DetailsAsked || string.IsNullOrWhiteSpace( text ) ) return false;
		r.Clarification = text.Trim();
		r.Trail.Add( ("Clarified", Now) );
		return true;
	}

	// Staff side ---------------------------------------------------------------

	internal (int Open, int Unclaimed, int Help, int Oldest) Snapshot()
	{
		var waiting = Open.Where( r => r.State == State.Waiting ).ToArray();
		var oldest = waiting.Length == 0 ? -1 : (int)(Now - waiting.Min( r => r.Filed ));
		return (Open.Count(), waiting.Length, waiting.Count( r => r.Help ), oldest);
	}

	internal (int Count, int Limit, int Lifetime, int Soonest) ClaimRoom()
	{
		var mine = Open.Where( r => r.State == State.Claimed && r.Mine ).ToArray();
		var soonest = mine.Length == 0 ? -1 : (int)Math.Max( 0, mine.Min( r => r.ClaimUntil ) - Now );
		return (mine.Length, ClaimLimit, ClaimSeconds, soonest);
	}

	internal string[] Unclaimed( int page ) => Page( Open.Where( r => r.State == State.Waiting ), page );
	internal string[] MyClaims( int page ) => Page( Open.Where( r => r.State == State.Claimed && r.Mine ), page );
	internal string[] HelpQueue( int page ) => Page( Open.Where( r => r.State == State.Waiting && r.Help ), page );
	internal string[] Invitations( int page ) => Page( Open.Where( r => r.Invited && !r.Mine ), page );
	internal string[] History( int page ) => Page( reports, page );

	/// <summary>The case text in the host's format (DrnStaffCaseText reads it).</summary>
	internal string Review( string id )
	{
		if ( Find( id ) is not { } r ) return null;
		var heading = r.State switch
		{
			State.Claimed when r.Mine => "Report · Claimed by you",
			State.Claimed => "Report · Already claimed",
			State.Resolved => "Report · Resolved",
			State.Withdrawn => "Report · Withdrawn",
			_ => r.Help ? "Report · Needs help" : "Report · Unclaimed"
		};
		var lines = new List<string> { heading, $"ID {r.Id:N}", $"From {r.Reporter}  •  About {r.Target}", $"Reason: {r.Reason}" };
		if ( r.DetailsAsked && r.Clarification == null ) lines.Add( "Clarification pending." );
		if ( r.Clarification != null ) lines.Add( $"Clarification: {r.Clarification}" );
		if ( r.State == State.Claimed && r.Mine )
			lines.Add( $"Claim remaining: {(int)Math.Max( 0, r.ClaimUntil - Now )}s | {(r.Renewed ? "Renewal used" : "Renewal available")}" );
		return string.Join( "\n", lines );
	}

	internal string Trail( string id )
	{
		if ( Find( id ) is not { } r || r.Trail.Count == 0 ) return "No report actions on this page.";
		return "Report trail 1/1\n" + string.Join( "\n", r.Trail.AsEnumerable().Reverse()
			.Select( t => $"{t.Label} | {r.Id:N} | {(int)(Now - t.At)}s ago" ) );
	}

	internal (bool Ok, string Message) Claim( string id, bool release )
	{
		if ( Find( id ) is not { } r || r.State is State.Resolved or State.Withdrawn ) return (false, "Report unavailable.");
		if ( release )
		{
			if ( !(r.State == State.Claimed && r.Mine) ) return (false, "You have not claimed this report.");
			r.State = State.Waiting;
			r.Mine = false;
			r.Trail.Add( ("Released", Now) );
			return (true, "Claim released.");
		}
		if ( r.State == State.Claimed ) return (false, r.Mine ? "You already claimed this report." : "Already claimed by another staff member.");
		if ( ClaimRoom().Count >= ClaimLimit ) return (false, $"Claim limit reached ({ClaimLimit}).");
		r.State = State.Claimed;
		r.Mine = true;
		r.Invited = false;
		r.Renewed = false;
		r.ClaimUntil = Now + ClaimSeconds;
		r.Trail.Add( ("Claimed", Now) );
		return (true, "Report claimed.");
	}

	internal (bool Ok, string Message) Renew( string id )
	{
		if ( Find( id ) is not { } r || !(r.State == State.Claimed && r.Mine) ) return (false, "You have not claimed this report.");
		if ( r.Renewed ) return (false, "This claim was already renewed.");
		r.Renewed = true;
		r.ClaimUntil = Now + ClaimSeconds;
		r.Trail.Add( ("Renewed", Now) );
		return (true, "Claim renewed.");
	}

	internal (bool Ok, string Message) AskDetails( string id )
	{
		if ( Find( id ) is not { } r || !(r.State == State.Claimed && r.Mine) ) return (false, "You have not claimed this report.");
		if ( r.DetailsAsked && r.Clarification == null ) return (false, "The reporter was already asked.");
		r.DetailsAsked = true;
		r.Clarification = null;
		r.Trail.Add( ("Details requested", Now) );
		return (true, "The reporter was asked for more details.");
	}

	internal (bool Ok, string Message) Resolve( string id, string outcome )
	{
		if ( Find( id ) is not { } r || !(r.State == State.Claimed && r.Mine) ) return (false, "You have not claimed this report.");
		r.State = State.Resolved;
		r.Mine = false;
		var label = outcome switch { "handled" => "Handled", "duplicate" => "Duplicate", "no_action" => "No action", _ => "Resolved" };
		r.Trail.Add( ($"Resolved: {label}", Now) );
		return (true, $"Report resolved: {label}.");
	}

	internal (bool Ok, string Message) Invitation( string id, bool accept )
	{
		if ( Find( id ) is not { } r || !r.Invited ) return (false, "Invitation unavailable.");
		r.Invited = false;
		r.Trail.Add( (accept ? "Second review accepted" : "Second review declined", Now) );
		return (true, accept ? "You joined the review." : "Invitation declined.");
	}

	// Text helpers -------------------------------------------------------------

	internal static string PlayerName( long account )
	{
		if ( account <= 0 ) return "Unknown player";
		var row = DrnRosterModel.Snapshot().FirstOrDefault( r => r.Account == account );
		if ( row != null ) return row.Name;
		// The seeded strangers (rp_roster_preview accounts) when no preview rows are showing.
		var index = account - 76561190000000001L;
		return index is >= 0 and < 200 ? $"Sample player {index + 1}" : "Offline player";
	}

	private static string Ago( double at )
	{
		var s = (int)Math.Max( 0, Now - at );
		return s < 60 ? $"{s} s ago" : s < 3600 ? $"{s / 60} min ago" : $"{s / 3600} h ago";
	}
}
#endif
