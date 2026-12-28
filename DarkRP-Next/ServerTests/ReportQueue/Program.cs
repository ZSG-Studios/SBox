// U4-31: submit, duplicates, cooldown, limits, track, clarify, withdraw, claim and resolve. The player page (drafts,
// review step) and the request handlers in GameManager.Reports.Server.cs are not covered.
global using Sandbox;
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var count = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }

	var accounts = new Dictionary<Guid, long>();
	Guid Join( long account ) { var id = Guid.NewGuid(); accounts[id] = account; return id; }
	Func<Guid, long> live = id => accounts.GetValueOrDefault( id );
	SessionReports Queue( string json )
	{
		FileSystem.Data.Content = json;
		var queue = new SessionReports();
		Check( queue.TryReload( out var error ), "policy loads: " + error );
		return queue;
	}
	Guid a = Join( 1 ), b = Join( 2 ), c = Join( 3 ), d = Join( 4 ), e = Join( 5 ), alt = Join( 1 );

	var q = Queue( "{\"OneOpenPerTarget\":true,\"CooldownSeconds\":30,\"PerReporter\":2,\"MaxClaimsPerStaff\":1,\"ClaimLifetimeSeconds\":120,\"AllowClaimRenewal\":true}" );
	ReportStatus Send( Guid from, Guid to, double now, out Guid id, string text = "rammed me with a car" ) => q.Submit( from, to, text, now, live, out id );

	Check( Send( a, a, 0, out _ ) == ReportStatus.Invalid && Send( a, alt, 0, out _ ) == ReportStatus.Invalid, "nobody reports themself, also from a second session" );
	Check( Send( a, b, 0, out _, "  " ) == ReportStatus.Invalid && Send( a, b, 0, out _, "<b>x" ) == ReportStatus.Invalid
		&& Send( a, b, 0, out _, new string( 'x', 241 ) ) == ReportStatus.Invalid && Send( a, Guid.NewGuid(), 0, out _ ) == ReportStatus.Invalid && q.Count == 0, "bad text or a departed target is refused" );
	Check( Send( a, b, 0, out var first ) == ReportStatus.Accepted && first != Guid.Empty && q.Count == 1, "accepted with a receipt" );
	Check( Send( a, b, 1, out var none ) == ReportStatus.AlreadyOpen && none == Guid.Empty, "a duplicate about the same player is refused" );
	Check( q.Submit( a, c, "second case", 10, live, out _, out var wait ) == ReportStatus.Cooldown && wait == 30, "cooldown answers with the accepted interval" );
	Check( Send( alt, c, 10, out _ ) == ReportStatus.Cooldown, "reconnecting does not clear it" );
	Check( Send( a, c, 30, out var second ) == ReportStatus.Accepted, "after the cooldown" );
	Check( Send( a, d, 60, out _ ) == ReportStatus.Full && q.Count == 2, "per-reporter limit" );
	Check( Send( a, d, 5, out _ ) == ReportStatus.Invalid, "time cannot run backwards" );

	// Track.
	Check( q.TryReadOwn( 1, 61, out var mine, out var limit, out _ ) && mine == 2 && limit == 2, "own count and limit" );
	Check( q.TryOwnOpenPage( 1, null, out var latest ) && latest.Single().Id == second, "latest receipt" );
	Check( q.TryOwnOpenPage( 1, 1, out var page ) && page.Select( r => r.Id ).SequenceEqual( new[] { first, second } ), "own open reports in order" );
	Check( q.TryOwnOpenPage( 2, 1, out var theirs ) && theirs.Length == 0 && q.FindOwnOpen( 2, first.ToString( "N" ) ) is null, "nobody reads another player's report" );
	Check( q.AgeSeconds( q.AtPage( 1 ), 90 ) == 90 && q.OldestAgeSeconds( 90 ) == 90, "age" );

	// Claim.
	var report = q.FindOpen( first, out var at );
	Check( at == 1 && report.Reason == "rammed me with a car", "found" );
	var staff = Guid.NewGuid();
	var admission = new object();
	Check( q.TryStartClaim( report, staff, admission, 100, out _ ) && !q.TryStartClaim( report, Guid.NewGuid(), new(), 100, out _ ), "one claim per case" );
	Check( !q.TryStartClaim( q.FindOpen( second, out _ ), staff, admission, 101, out var refusal ) && refusal is { Count: 1, Limit: 1 }, "claims per reviewer are capped" );
	Check( !q.CanWithdraw( 1, first.ToString( "N" ), report ), "a claimed report cannot be withdrawn" );

	// Clarify.
	var claim = report.Claim;
	Check( report.TryRequestDetails( claim ) && !report.TryRequestDetails( claim ) && report.DetailsPending, "one request for details, pending" );
	Check( !q.TryAddClarification( 2, first.ToString( "N" ), "not mine" ) && q.TryAddClarification( 1, first.ToString( "N" ), "it was at the bank" )
		&& !q.TryAddClarification( 1, first.ToString( "N" ), "again" ) && !report.DetailsPending && report.Clarification == "it was at the bank", "only the author answers, once" );
	Check( report.TryGiveGuidance( claim, "garage" ) && !report.TryGiveGuidance( claim, "jobs" ) && claim.TryAcknowledge() && !claim.TryAcknowledge(), "guidance and acknowledgement once" );

	// Renewal and expiry.
	Check( claim.TryRenew( 200 ) && !claim.TryRenew( 201 ) && report.ClaimAt( 319 ) == claim, "renewed once" );
	Check( report.ClaimAt( 320 ) is null && q.Count == 2 && report.Clarification is not null, "an expired claim leaves the case open" );
	Check( !report.TryRequestDetails( claim ), "the old claim can no longer act" );

	// Withdraw and resolve.
	var other = q.FindOpen( second, out _ );
	Check( !q.TryWithdraw( 2, second.ToString( "N" ), other ) && q.TryWithdraw( 1, second.ToString( "N" ), other ) && q.Count == 1, "the author withdraws" );
	Check( q.Resolve( first ) && !q.Resolve( first ) && q.Count == 0, "resolved once" );
	Check( Send( a, b, 400, out _ ) == ReportStatus.Accepted, "the same pair can report again once closed" );

	// Policy.
	var closed = Queue( "{\"Enabled\":false}" );
	Check( closed.Submit( a, b, "x y", 0, live, out _ ) == ReportStatus.Disabled && !closed.AllowWithdrawal, "off switch" );
	var small = Queue( "{\"Capacity\":2,\"PerReporter\":2}" );
	Check( small.Submit( a, b, "one", 0, live, out _ ) == ReportStatus.Accepted && small.Submit( c, b, "two", 0, live, out _ ) == ReportStatus.Accepted
		&& small.Submit( d, b, "three", 0, live, out _ ) == ReportStatus.Full, "city-wide capacity" );
	var hidden = Queue( "{\"ShowMyReports\":false}" );
	Check( hidden.Submit( a, b, "one", 0, live, out var kept ) == ReportStatus.Accepted && !hidden.TryOwnOpenPage( 1, null, out _ ) && hidden.FindOwnOpen( 1, kept.ToString( "N" ) ) is null, "personal lookup can be hidden" );
	FileSystem.Data.Content = "{\"PerReporter\":\"many\"}";
	Check( !hidden.TryReload( out var bad ) && bad.Contains( "Cannot load" ) && !hidden.ShowMyReports, "a bad file keeps the last good policy" );

	Console.WriteLine( $"ReportQueue passed {count} checks" );
} );

namespace Sandbox
{
	public static class FileSystem { public static FileDouble Data { get; } = new(); }
	public sealed class FileDouble
	{
		public string Content;
		public bool FileExists( string path ) => Content is not null;
		public string ReadAllText( string path ) => Content;
	}
	public static class Log { public static void Info( string s ) { } public static void Warning( string s ) { } }
	public static class Application { public static bool IsDedicatedServer => true; }
	public static class Networking { public static bool IsHost => true; }
	public sealed class Scene { public bool IsDestroyed; public bool IsValid() => true; }
	public static class Game { public static bool IsOnMenu => false; public static Scene ActiveScene = new(); }
}

namespace DarkRPNext
{
	public static partial class RpConfig
	{
		static partial void DiagnoseReports();
		static partial void AppendReportStatus( ref string summary );
	}
}
