using DarkRPNext;
using System;
using System.Linq;

// Editor dev session: city summary, law page and the advisory ballot (see GameManager.DevSession.cs). Test values in
// memory. Never compiled with SERVER, inert unless DrnDevSession.Active, and the host's handlers are untouched.
public sealed partial class GameManager
{
#if !SERVER
	private const string DevPollQuestion = "Should the city open a second park?";
	private const int DevPollSeconds = 120;
	private static readonly string[] devPollChoices = { "Yes, near the river", "Yes, downtown", "No" };

	private static readonly string[] devLawTexts =
	{
		"No weapons may be drawn inside the city hall.",
		"Vehicles must stop for pedestrians at marked crossings.",
		"Shops close their doors between 02:00 and 06:00.",
		"Fishing is allowed only from the public pier and the north bank of the river, never from bridges, "
			+ "boats moored in the harbour or private docks, and every catch above the posted size must be returned to the water.",
		"Street racing is banned on every road inside the city limits.",
		"Medics may enter any building to treat an injured citizen.",
		"Fireworks need a permit from the mayor's office.",
		"Taxis must display their fare before a ride starts.",
		"Loitering at the bank entrance is not allowed after dark.",
		"Police must identify themselves before a search.",
		"Market stalls close one hour after sunset.",
		"Noise must stay low in residential streets after 23:00.",
		"Owners must keep property doors in working order.",
		"Graffiti on public buildings is a fineable offence.",
	};

	/// <summary>Editor only: how many test laws the dev session answers (0 shows the empty state).</summary>
	[ConVar( "rp_dev_laws", Help = "Editor dev session only: number of test laws, 0-40 (default 3). 14 pages past the first page; law 4 is long." )]
	public static int DevLawCount { get; set; } = 3;

	private static string[] DevLaws()
	{
		var count = Math.Clamp( DevLawCount, 0, 40 );
		return Enumerable.Range( 0, count ).Select( i => i < devLawTexts.Length ? devLawTexts[i]
			: $"{devLawTexts[i % devLawTexts.Length]} (copy {i / devLawTexts.Length + 1})" ).ToArray();
	}

	// One test ballot per two-minute cycle; a new cycle is a new ballot and clears the vote.
	private long devBallotCycle = -1;
	private Guid devBallotId;
	private int devBallotChoice;

	private (Guid Id, double Remaining) DevBallot()
	{
		var now = Time.NowDouble;
		var cycle = (long)Math.Floor( now / DevPollSeconds );
		if ( cycle != devBallotCycle )
		{
			devBallotCycle = cycle;
			devBallotId = Guid.NewGuid();
			devBallotChoice = 0;
		}
		return (devBallotId, (cycle + 1) * DevPollSeconds - now);
	}

	// Hooks declared beside the host RPCs; the caller is read here, inside the same RPC call.
	partial void DevCitySummaryRequest( Guid token ) => DevCitySummary( Rpc.Caller, token );
	partial void DevLawPageRequest( int page, Guid token ) => DevLawPage( Rpc.Caller, page, token );
	partial void DevBallotViewRequest() => DevBallotView( Rpc.Caller );
	partial void DevVoteRequest( string code, int choice ) => DevVote( Rpc.Caller, code, choice );

	/// <summary>A representative in office with a ten-minute term countdown and one open test poll.</summary>
	private void DevCitySummary( Connection caller, Guid token )
	{
		if ( DevSessionFor( caller ) is not { } dev || token == Guid.Empty || !DevPaced( dev ) ) return;
		var cycle = (int)(600 - Math.Floor( Time.NowDouble ) % 600);
		var poll = (int)Math.Ceiling( DevBallot().Remaining );
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveCitySummary( Connection.Local.Id, token, true, true, "Test representative", (int)CityElectionPhase.Term, cycle,
				DevPollQuestion, poll, DevLaws().Length );
	}

	private void DevLawPage( Connection caller, int page, Guid token )
	{
		if ( DevSessionFor( caller ) is not { } dev || page is < 1 or > 999 || token == Guid.Empty || !DevPaced( dev ) ) return;
		var laws = DevLaws();
		var first = (page - 1) * LawPageSize;
		var rows = laws.Skip( first ).Take( LawPageSize ).Select( ( text, i ) => $"{first + i + 1}\tdev.law_{first + i + 1}\t{text}" );
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveLawPage( Connection.Local.Id, token, page, first + LawPageSize < laws.Length, string.Join( "\n", rows ) );
	}

	/// <summary>Opens the test poll in the ballot panel, as rp_ballot does on a host. No live tally, like the host.</summary>
	private void DevBallotView( Connection caller )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		var (id, remaining) = DevBallot();
		if ( remaining is not (> 0 and <= 600) ) return;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveBallotView( Connection.Local.Id, id, DevPollQuestion, string.Join( "\n", devPollChoices ), remaining );
	}

	/// <summary>rp_vote: without a code shows the poll as text; with the current code records one vote, with the host's replies.</summary>
	private void DevVote( Connection caller, string code, int choice )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		var (id, _) = DevBallot();
		if ( string.IsNullOrEmpty( code ) )
		{
			var choices = string.Join( " ", devPollChoices.Select( ( label, i ) => $"{i + 1}. {label}" ) );
			DevReply( dev, $"{DevPollQuestion} {choices} | rp_vote {id:N} <number>" );
			return;
		}
		if ( !Guid.TryParseExact( code, "N", out var ballot ) || ballot != id )
		{
			DevReply( dev, "That ballot is no longer available." );
			return;
		}
		if ( devBallotChoice != 0 ) { DevReply( dev, "You have already voted." ); return; }
		if ( choice < 1 || choice > devPollChoices.Length ) { DevReply( dev, "Select a listed choice number." ); return; }
		devBallotChoice = choice;
		DevReply( dev, "Vote recorded." );
	}
#endif
}
