// B-36: "rp start" and "rp deliver" no longer run the old route to any aimed ground.
var checks = 0;
var failed = 0;
void Check( bool ok, string what )
{
	checks++;
	if ( ok ) return;
	failed++;
	Console.WriteLine( "FAIL " + what );
}

var host = new GameManager();
var player = new Connection();
Rpc.Caller = player;
host.sessions[player.Id] = new();

foreach ( var (entry, send) in new (string, Action<string>)[] { ("console", host.Typed), ("screen", host.Screen) } )
	foreach ( var action in new[] { "start", "deliver" } )
	{
		Time.NowDouble += 1;
		host.Ran.Clear();
		host.Replies.Clear();
		send( action );
		Check( host.Ran.Count == 0 && host.Replies.SequenceEqual( [GameManager.CourierRouteClosedReply] ),
			$"{entry} {action}: refused with the dispatcher message, never run" );
		send( action );
		Check( host.Ran.Count == 0 && host.Replies.Count == 1, $"{entry} {action}: a repeat inside the request budget is silent" );
	}

foreach ( var action in new[] { "help", "cancel", "shift", "courier" } )
{
	host.Ran.Clear();
	host.Typed( action );
	Check( host.Ran.SequenceEqual( [action] ), $"{action} still runs" );
}

Time.NowDouble += 1;
host.Replies.Clear();
host.Ready = false;
host.Ran.Clear();
host.Typed( "start" );
Check( host.Ran.Count == 0 && host.Replies.Count == 0, "without a ready profile nothing runs and nothing is said" );

Console.WriteLine( failed == 0 ? $"CourierRoute passed {checks} checks" : $"CourierRoute: {failed} of {checks} checks FAILED" );
return failed == 0 ? 0 : 1;

public sealed class Connection { public Guid Id = Guid.NewGuid(); }
static class Networking { public static bool IsHost = true; }
static class Time { public static double NowDouble = 10; }
static class Rpc
{
	public static Connection Caller;
	public sealed class HostAttribute : Attribute { }
}
namespace DarkRPNext { }

public sealed partial class GameManager
{
	internal sealed class Session { public double NextRequest; }
	internal readonly Dictionary<Guid, Session> sessions = new();
	internal readonly List<string> Ran = new(), Replies = new();
	internal bool Ready = true;
	private bool ProfileReady( Connection c ) => Ready;
	private void Reply( Connection to, string message ) => Replies.Add( message );
	private void RunRoleplay( Connection caller, string action, Guid ticket ) => Ran.Add( action );
	private IDisposable ScreenReplies() => null;
	internal void Typed( string action ) => RequestRoleplay( action, Guid.Empty );
	internal void Screen( string action ) => RequestScreenRoleplay( action, Guid.Empty );
}
