using Sandbox;

var failed = new List<string>();
var passed = 0;
void Check( bool ok, string what ) { if ( ok ) passed++; else failed.Add( what ); Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); }

Connection Join( string name, float x, bool alive = true, bool spectator = false )
{
	var c = new Connection { Name = name, Spectator = spectator };
	Connection.All.Add( c );
	if ( alive ) Game.ActiveScene.Players.Add( new Player { Network = new() { Owner = c }, WorldPosition = new( x ) } );
	return c;
}

var staff = Join( "staff", 0, spectator: true );
var watched = Join( "watched", 5000 );
var friend = Join( "friend", 5200 );
var stranger = Join( "stranger", 9000 );
var near = Join( "near staff", 100 );
var ghost = Join( "dead", 0, alive: false );
var host = new DrnStaffAdmin();
DrnCommsVoice.Receive( 600 );

// Who the host names.
host.Sync();
Check( DrnStaffAdmin.IsVoiceListener( staff.Id ) && !DrnStaffAdmin.IsVoiceListener( watched.Id ) && !DrnStaffAdmin.IsVoiceListener( near.Id ),
	"the host names only those holding drn.spectate" );
host.Forget(); host.Sync();
Check( !DrnStaffAdmin.IsVoiceListener( staff.Id ), "an unchanged list is not sent again" );
host.Join(); host.Sync();
Check( DrnStaffAdmin.IsVoiceListener( staff.Id ), "someone joining gets it sent again" );

// The speaker's side: who the voice is not sent to.
IEnumerable<Connection> Skipped( Connection speaker ) { Connection.Local = speaker; return DrnCommsVoice.OutOfRange().ToArray(); }
Check( !Skipped( friend ).Contains( staff ) && !Skipped( stranger ).Contains( staff ), "a living speaker sends to a spectator at any range" );
Check( Skipped( friend ).Contains( near ) && Skipped( stranger ).Contains( watched ), "and to nobody else out of range" );
Check( Skipped( ghost ).Contains( staff ), "a speaker with no body is sent to nobody, spectators included" );

// The spectator's side.
Connection.Local = staff;
Check( DrnCommsVoice.Hears( near ) && !DrnCommsVoice.Hears( friend ) && !DrnCommsVoice.Hears( watched ),
	"not spectating, staff hear only their own surroundings, though more reaches their client" );
DrnCommsVoice.ListenFrom = new Vector3( 5000 );
Check( DrnCommsVoice.Hears( watched ) && DrnCommsVoice.Hears( friend ), "spectating: the watched player and who is near them" );
Check( !DrnCommsVoice.Hears( near ) && !DrnCommsVoice.Hears( stranger ), "and nobody they could not hear themselves" );
Check( !DrnCommsVoice.Hears( ghost ), "nor the dead" );
DrnCommsVoice.ListenFrom = null;
Check( !DrnCommsVoice.Hears( watched ) && DrnCommsVoice.Hears( near ), "stopped: own surroundings again" );

// The speaker is a spectator: their own voice leaves from their body, not from where they watch.
Connection.Local = staff;
DrnCommsVoice.ListenFrom = new Vector3( 5000 );
var sentTo = Skipped( staff ).ToArray();
Check( !sentTo.Contains( near ) && sentTo.Contains( watched ) && sentTo.Contains( friend ), "spectating, your own voice still goes only to your surroundings" );
DrnCommsVoice.ListenFrom = null;

// Voice distance off: nothing is narrowed for anyone.
DrnCommsVoice.Receive( 0 );
Check( !Skipped( friend ).Any() && DrnCommsVoice.Hears( stranger ), "range 0: everybody hears everybody" );
DrnCommsVoice.Receive( 600 );

// The list itself.
var second = Join( "second staff", 8000, spectator: true );
var leaving = Join( "leaving staff", 8100, spectator: true );
leaving.IsActive = false;
host.Sync();
Check( DrnStaffAdmin.IsVoiceListener( staff.Id ) && DrnStaffAdmin.IsVoiceListener( second.Id ) && !DrnStaffAdmin.IsVoiceListener( leaving.Id ),
	"every connected spectator is named, one who is leaving is not" );
host.Say( $"nonsense,,{Guid.Empty:N},{second.Id:N}" );
Check( DrnStaffAdmin.IsVoiceListener( second.Id ) && !DrnStaffAdmin.IsVoiceListener( staff.Id ) && !DrnStaffAdmin.IsVoiceListener( Guid.Empty ),
	"a new list replaces the old one; junk and the empty id are never listeners" );
host.Say( null );
Check( !DrnStaffAdmin.IsVoiceListener( second.Id ), "an empty list names nobody" );

// Losing the permission.
staff.Spectator = false;
host.Sync();
Check( !DrnStaffAdmin.IsVoiceListener( staff.Id ) && Skipped( friend ).Contains( staff ), "without drn.spectate the voice stops being sent" );

Console.WriteLine( failed.Count == 0 ? $"StaffSpectate: {passed} checks passed." : $"StaffSpectate failed {failed.Count}: {string.Join( "; ", failed )}" );
return failed.Count == 0 ? 0 : 1;

public partial class DrnStaffAdmin
{
	public void Forget() => voiceListeners.Clear();
	public void Join() => sentVoiceListeners = null;
	public void Sync() => SyncVoiceListeners();
	public void Say( string ids ) => VoiceListeners( ids );
	private static bool Has( Connection c, string capability ) => capability == DrnStaffCapability.Spectate && c.Spectator;
}
public static class DrnStaffCapability { public const string Spectate = "drn.spectate"; }

namespace Sandbox
{
	public record struct Vector3( float x, float y = 0, float z = 0 )
	{
		public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
	}
	public class Connection
	{
		public static List<Connection> All = [];
		public static Connection Local;
		public Guid Id = Guid.NewGuid();
		public string Name;
		public bool Spectator, IsActive = true;
	}
	public class NetworkOwner { public Connection Owner; }
	public class GameObject { public bool IsDestroyed; }
	public class Player
	{
		public NetworkOwner Network;
		public GameObject GameObject = new();
		public Vector3 WorldPosition;
		public bool IsValid() => true;
	}
	public class Voice
	{
		public NetworkOwner Network = new();
		public bool IsRecording;
		public float LastPlayed;
		public bool IsValid() => true;
	}
	public class Camera { public Vector3 WorldPosition; public bool IsValid() => true; }
	public class Scene
	{
		public List<Player> Players = [];
		public Camera Camera = new();
		public IEnumerable<T> GetAll<T>() => Players.OfType<T>();
	}
	public static class Game { public static Scene ActiveScene = new(); }
	public sealed class RpcNamespace { }
	public static class NetFlags { public const int HostOnly = 1; }
	public static class Rpc { public sealed class BroadcastAttribute( int flags ) : Attribute { public int Flags = flags; } }
}
