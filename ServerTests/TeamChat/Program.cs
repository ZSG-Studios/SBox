var failures = 0;
var count = 0;
void Check( bool ok, string what ) { count++; if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } }

var host = new Host();
Game.ActiveScene = host.Scene;
var police = new[] { "police" };
Connection Join( long account, string job, float x )
{
	var c = new Connection { SteamId = new( account ) };
	Connection.All.Add( c );
	var player = new Player { WorldPosition = new( x ), Network = new() { Owner = c }, PlayerData = new() { Scene = host.Scene, Network = new() { Owner = c } } };
	host.Scene.Players.Add( player );
	host.sessions[c.Id] = new Session();
	Rp.Jobs.Held[c] = job;
	return c;
}
var sender = Join( 1, "police", 0 );
var mate = Join( 2, "police", 100 );
var farMate = Join( 3, "police", 9000 );
var citizen = Join( 4, "citizen", 10 );
var chief = Join( 5, "police_chief", 10 );
var policy = host.chatConfig.Current;
Player Pawn( Connection c ) => host.Scene.Players.Single( p => p.Network.Owner == c );
Func<Connection, bool> Team( int range, Func<Connection, bool> prior = null ) =>
	host.Team( sender, Pawn( sender ), policy, range, prior );
long[] Heard( Func<Connection, bool> filter ) => Connection.All.Where( filter ).Select( c => c.SteamId.Value ).ToArray();
bool Is( long[] got, params Connection[] want ) => got.SequenceEqual( want.Select( c => c.SteamId.Value ) );

Check( Is( Heard( Team( 0 ) ), sender, mate, farMate ), "with no team range, everyone in the job hears, however far; nobody else" );
Check( Is( Heard( Team( 500 ) ), sender, mate ), "with a team range, only the job members within it" );
Check( Team( 0 )( null ) == false, "no recipient, no line" );
var stranger = new Connection { SteamId = new( 9 ) };
Check( !Team( 0 )( stranger ), "a connection that was not there when the line was said gets nothing" );
var said = Team( 0 );
Rp.Jobs.Held[mate] = "citizen";
Check( Is( Heard( said ), sender, farMate ), "a mate who left the job before delivery gets nothing" );
Rp.Jobs.Held[mate] = "police";
Rp.Jobs.Held[citizen] = "police";
Check( !said( citizen ), "someone who took the job after it was said does not get it" );
Rp.Jobs.Held[citizen] = "citizen";
var again = Team( 0 );
host.sessions[farMate.Id] = new Session();
Check( Is( Heard( again ), sender, mate ), "a replaced session gets nothing" );
Check( Is( Heard( Team( 0, c => c != mate ) ), sender, farMate ), "an earlier filter can only narrow" );
var leaving = Team( 0 );
Rp.Jobs.Held[sender] = "citizen";
Check( Heard( leaving ).Length == 0, "if the sender leaves the job, the line reaches nobody" );

Console.WriteLine( failures == 0 ? $"TeamChat passed {count} checks" : $"{failures} of {count} checks FAILED" );
return failures == 0 ? 0 : 1;

internal sealed partial class Host
{
	internal readonly Scene Scene = new();
	internal readonly Dictionary<Guid, Session> sessions = new();
	internal readonly ChatConfig chatConfig = new();
	private bool RoleplayChatHost() => true;
	private bool ProfileReady( Connection owner ) => sessions.ContainsKey( owner.Id );
	internal Func<Connection, bool> Team( Connection sender, Player source, RoleplayChatPolicy policy, int range, Func<Connection, bool> prior ) =>
		ScopedChatFilter( sender, source, policy, range, prior, Rp.Jobs.Held[sender] );
}

internal sealed class Session { }
internal sealed class RoleplayChatPolicy { }
internal sealed class ChatConfig { internal readonly RoleplayChatPolicy Current = new(); }
internal sealed class RpConfig { internal static readonly RpConfig Current = new(); }
internal static class Rp
{
	internal static class Jobs
	{
		internal static readonly Dictionary<Connection, string> Held = new();
		internal static bool TryGetCurrent( Connection c, out string job ) => Held.TryGetValue( c, out job );
	}
}
internal static class Networking { internal static bool IsHost => true; }
internal static class Game { internal static Scene ActiveScene; }
internal static class Validity { internal static bool IsValid( this object o ) => o is not null; }
internal readonly record struct SteamId( long Value );
internal sealed class Connection
{
	internal static readonly List<Connection> All = new();
	internal Guid Id = Guid.NewGuid();
	internal SteamId SteamId;
	internal bool IsActive => All.Contains( this );
	internal static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
}
internal sealed class Scene
{
	internal readonly List<Player> Players = new();
	internal IEnumerable<T> GetAll<T>() => Players.Cast<T>();
}
internal readonly record struct Position( float X )
{
	internal float Distance( Position other ) => Math.Abs( X - other.X );
}
internal sealed class GameObject { internal bool IsDestroyed; }
internal sealed class Net { internal Connection Owner; }
internal sealed class PlayerData
{
	internal GameObject GameObject = new();
	internal Scene Scene;
	internal Net Network;
}
internal sealed class Player
{
	internal GameObject GameObject = new();
	internal Position WorldPosition;
	internal float Health = 100;
	internal Net Network;
	internal PlayerData PlayerData;
}
