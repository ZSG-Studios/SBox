using DarkRPNext;

// U4-19 on the host: only the exact open ballot, an original voter, one choice, before the deadline is "Vote recorded.";
// every other request is told why, so a request that was only sent is never confused with a counted vote.
var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

var voter = new Connection( 11 );
var second = new Connection( 22 );
var late = new Connection( 44 );
Connection.All = new() { voter, second, late };
var host = new GameManager();
var id = host.Open( new long[] { 11, 22 }, closes: 100 );
var code = id.ToString( "N" );

string Vote( Connection who, string ballot, int choice )
{
	Time.NowDouble += 1;
	RealTime.NowDouble += 1;
	host.Replies.Clear();
	host.Cast( who, ballot, choice );
	return host.Replies.Count == 1 ? host.Replies[0] : $"<{host.Replies.Count} replies>";
}

Check( Vote( voter, Guid.NewGuid().ToString( "N" ), 1 ) == "That ballot is no longer available.", "another ballot's id is refused" );
Check( Vote( voter, "nonsense", 1 ) == "Use rp_vote for the current ballot code.", "a malformed code is refused" );
Check( Vote( late, code, 1 ) == "Only players present when voting opened may vote.", "a late account is refused" );
Check( Vote( voter, code, 9 ) == "Select a listed choice number.", "an unlisted choice is refused" );
Check( host.Turnout == 0, "nothing was counted by the refusals" );
Check( Vote( voter, code, 2 ) == "Vote recorded." && host.Turnout == 1, "an eligible vote is recorded" );
Check( Vote( voter, code, 1 ) == "You have already voted." && host.Turnout == 1, "a second vote is refused" );
RealTime.NowDouble = 99;
Check( Vote( second, code, 1 ) is "<0 replies>" && host.Turnout == 1, "at the deadline nothing is counted and nothing says recorded" );
Check( GameManager.Logged.Count( x => x ) == 1, "only the recorded vote is logged as counted" );

Console.WriteLine( failures == 0 ? "BallotReply passed" : $"BallotReply: {failures} failed" );
return failures;

public sealed class Connection
{
	public static List<Connection> All;
	public Connection( long id ) => SteamId = new( id );
	public Guid Id { get; } = Guid.NewGuid();
	public SteamId SteamId { get; }
}
public readonly record struct SteamId( long Value );
public static class Time { public static double NowDouble = 1; }
public static class RealTime { public static double NowDouble = 1; }
public sealed class RpConfig { public static RpConfig Current = new(); }
public sealed record BallotText( string Question, string[] Labels );

public sealed partial class GameManager
{
	private sealed class Session { internal double NextRequest; }
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly CivicBallots<int> polls = new( 1 );
	private CivicBallot<int> poll;
	private BallotText proposal;
	private object Scene => this;
	public readonly List<string> Replies = new();
	public static readonly List<bool> Logged = new();

	public Guid Open( long[] accounts, double closes )
	{
		poll = polls.Open( accounts, new[] { 1, 2, 3 }, RealTime.NowDouble, closes );
		proposal = new( "Where?", new[] { "Hill", "River", "Park" } );
		return poll.Id;
	}
	public int Turnout => poll.Turnout;
	public void Cast( Connection who, string code, int choice )
	{
		sessions.TryAdd( who.Id, new Session() );
		HandleVote( who, code, choice );
	}

	private bool ProfileReady( Connection who ) => true;
	private bool VotingEnabled() => true;
	private void AdvancePollState() { }
	private bool CurrentProposalRequest( Connection who, Session session, RpConfig settings ) => true;
	private void ReplyIfCurrent( Connection who, string text, Func<bool> current ) { if ( current() ) Replies.Add( text ); }
	private void CancelReminder( Session session ) { }
	private void LogBallot( Connection who, string question, IReadOnlyList<string> labels, int choice, bool counted ) => Logged.Add( counted );
}
