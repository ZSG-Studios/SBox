return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); checks++; }

	var me = new Connection( 1, "Me" );
	var rival = new Connection( 2, "Ada\tTab" );
	Connection.All = [me, rival];
	var game = new GameManager();
	GameManager.Current = game;
	game.sessions[me.Id] = new object();
	var mine = game.reports.Add( reporter: 1, target: 2, "Griefing", submitted: 40 );
	var theirs = game.reports.Add( reporter: 2, target: 1, "Spam", submitted: 40 );
	var gone = game.reports.Add( reporter: 1, target: 9, "Cheating\nnow", submitted: 90 );
	RealTime.NowDouble = 100;

	string Ask( string ids ) { game.Sent = null; game.Show( me, Guid.NewGuid(), ids ); return game.Sent; }

	Check( Ask( mine ) == $"{mine}\t60\tGriefing\tAda Tab", "own row: age, reason and name, with tabs flattened" );
	Check( Ask( theirs ) == "", "another player's report is never described" );
	Check( Ask( gone ) == $"{gone}\t10\tCheating now\t", "a player who left has no name; line breaks are flattened" );
	Check( Ask( $"{mine},{theirs},{gone},{mine}" ).Split( '\n' ).Length == 2, "at most three ids are read" );
	Check( Ask( "" ) is null && Ask( new string( 'a', 201 ) ) is null, "empty or oversized requests get no reply" );
	game.Budget = false;
	Check( Ask( mine ) is null, "over the read pace: no reply" );
	game.Budget = true;
	game.reports.ShowMyReports = false;
	Check( Ask( mine ) is null, "own reports hidden by policy" );
	game.reports.ShowMyReports = true;
	game.Show( me, Guid.Empty, mine );
	Check( game.Sent is null, "no request token, no reply" );

	Console.WriteLine( $"ReportTitles passed {checks} checks." );
} );

public sealed class Connection( long steam, string name )
{
	public static List<Connection> All = [];
	public Guid Id = Guid.NewGuid();
	public (long Value, int Unused) SteamId = (steam, 0);
	public string DisplayName = name;
	public bool IsActive = true;
}

public static class RealTime { public static double NowDouble; }

public static class Rpc
{
	public static IDisposable FilterInclude( Connection c ) => new Scope();
	private sealed class Scope : IDisposable { public void Dispose() { } }
}

public sealed class SessionReport { public long Reporter, Target; public string Reason; public double SubmittedAt; }

public sealed class Reports
{
	private readonly Dictionary<string, SessionReport> rows = new();
	public bool ShowMyReports = true;
	public string Add( long reporter, long target, string reason, double submitted )
	{
		var id = Guid.NewGuid().ToString( "N" );
		rows[id] = new() { Reporter = reporter, Target = target, Reason = reason, SubmittedAt = submitted };
		return id;
	}
	public SessionReport FindOwnOpen( long reporter, string id ) => rows.GetValueOrDefault( id ) is { } r && r.Reporter == reporter ? r : null;
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public readonly Dictionary<Guid, object> sessions = new();
	public readonly Reports reports = new();
	private bool reportPolicyAttempted;
	public bool Budget = true;
	public string Sent;

	public void Show( Connection actor, Guid request, string ids ) => ShowOwnReportTitles( actor, request, ids );
	private bool ProfileReady( Connection c ) => sessions.ContainsKey( c.Id );
	private bool BeginReportLookup( Connection c ) => Budget;
	private bool CurrentReportAuthor( Connection c, object admission, long account ) => sessions.GetValueOrDefault( c.Id ) == admission;
	private void LoadReportPolicy() => reportPolicyAttempted = true;
	private void ReceiveOwnReportTitles( Guid recipient, Guid request, string rows ) => Sent = rows;
}
