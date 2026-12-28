// The real prop cost charge (bank stood in) and the real voice range rules (players stood in). Audio, the voice
// component and the building call that passes the root count are not covered.
global using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var count = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }

	// ---- P-15 costs ----
	var bank = GameManager.Current = new GameManager();
	var actor = new Connection();
	RpConfig.Current = new RpConfigValues { PropSpawnCost = 0 };
	Check( DrnPropCost.Charge( actor, 3 ) && bank.Charges.Count == 0, "free by default" );
	RpConfig.Current.PropSpawnCost = 25;
	Check( DrnPropCost.Charge( actor, 1 ) && bank.Charges[^1] == (25, "Prop spawn"), "one root costs the price" );
	Check( DrnPropCost.Charge( actor, 4 ) && bank.Charges[^1] == (100, "Prop spawn x4"), "a paste costs per root" );
	Check( DrnPropCost.Charge( actor, 0 ) && DrnPropCost.Charge( null, 2 ) && bank.Charges.Count == 2, "nothing to charge" );
	bank.Result = DrnBankRefusal.Unavailable;
	Check( !DrnPropCost.Charge( actor, 1 ) && DrnBuildRefusals.Sent.Count == 1, "a refused charge refuses the spawn and says why" );
	bank.Result = DrnBankRefusal.None;
	bank.Throws = true;
	Check( !DrnPropCost.Charge( actor, 1 ) && DrnBuildRefusals.Sent.Count == 2, "a failing bank refuses too" );
	bank.Throws = false;
	RpConfig.Current.PropSpawnCost = int.MaxValue;
	Check( !DrnPropCost.Charge( actor, 2 ) && bank.Charges.Count == 3, "a total too large is never charged" );
	Networking.IsHost = false;
	Check( DrnPropCost.Charge( actor, 1 ) && bank.Charges.Count == 3, "only the host charges" );
	Networking.IsHost = true;

	// ---- P-21 proximity voice ----
	var scene = Game.ActiveScene = new Scene();
	Connection me = Connection.Local = new(), near = new(), edge = new(), far = new(), dead = new();
	Connection.All = new() { me, near, edge, far, dead };
	Player Stand( Connection c, float x ) { var p = new Player { WorldPosition = new( x ), Network = new() { Owner = c } }; scene.Players.Add( p ); return p; }
	var mine = Stand( me, 0 );
	Stand( near, 100 ); Stand( edge, 264 ); Stand( far, 265 );
	Check( DrnCommsVoice.Hears( far ) && !DrnCommsVoice.OutOfRange().Any(), "range 0 is map-wide" );
	var changes = 0;
	DrnCommsVoice.Changed += () => changes++;
	DrnCommsVoice.Receive( 200 ); DrnCommsVoice.Receive( 200 );
	Check( DrnCommsVoice.Range == 200 && changes == 1, "the range arrives once" );
	Check( DrnCommsVoice.Hears( near ) && DrnCommsVoice.Hears( edge ) && !DrnCommsVoice.Hears( far ) && !DrnCommsVoice.Hears( dead ) && DrnCommsVoice.Hears( me ), "heard within range plus the edge slack" );
	Check( DrnCommsVoice.OutOfRange().SequenceEqual( new[] { far, dead } ), "voice is not sent to the far or the dead" );
	mine.GameObject.IsDestroyed = true;
	Check( DrnCommsVoice.OutOfRange().Count() == 4, "a speaker without a body reaches nobody" );
	scene.Camera = new() { WorldPosition = new( 250 ) };
	Check( DrnCommsVoice.Hears( far ), "a dead listener hears from where the camera is" );
	DrnCommsVoice.Receive( -5 );
	Check( DrnCommsVoice.Range == 0, "a negative range is off" );

	Console.WriteLine( $"ClauseGaps passed {count} checks" );
} );

// Stand-ins.
public enum DrnBankRefusal { None, Unavailable }
public enum DrnBuildRefusal { NoFunds }
public static class DrnBuildRefusals { public static readonly List<Connection> Sent = new(); public static void Send( Connection c, DrnBuildRefusal r ) => Sent.Add( c ); }
public sealed class RpConfigValues { public int PropSpawnCost; }
public static class RpConfig { public static RpConfigValues Current; }
public sealed class GameManager
{
	public static GameManager Current;
	public readonly List<(int, string)> Charges = new();
	public DrnBankRefusal Result;
	public bool Throws;
	public DrnBankRefusal BankCharge( Connection c, int amount, string what, Guid id ) { if ( Throws ) throw new Exception( "bank down" ); Charges.Add( (amount, what) ); return Result; }
}
public static class Networking { public static bool IsHost = true; }
public static class Log { public static void Warning( string s ) { } }
public static class RealTime { public static double NowDouble; }
public sealed class Connection { public static Connection Local; public static List<Connection> All = new(); public readonly Guid Id = Guid.NewGuid(); }
// Nobody here is staff: the range rules are those for ordinary listeners.
public static class DrnStaffAdmin { public static bool IsVoiceListener( Guid connection ) => false; }
public readonly record struct Vector3( float x ) { public float Distance( Vector3 other ) => Math.Abs( x - other.x ); }
public sealed class Camera { public Vector3 WorldPosition; public bool IsValid() => true; }
public sealed class Body { public bool IsDestroyed; }
public sealed class Net { public Connection Owner; }
public sealed class Player { public Vector3 WorldPosition; public Net Network; public Body GameObject = new(); public bool IsValid() => true; }
public sealed class Voice { public Net Network; public float Distance, LastPlayed; public bool IsRecording; public bool IsValid() => true; }
public sealed class Scene
{
	public readonly List<Player> Players = new();
	public Camera Camera;
	public bool IsEditor;
	public IEnumerable<T> GetAll<T>() => Players.OfType<T>();
}
public static class Game { public static Scene ActiveScene; }
public enum Stage { FinishUpdate }
public abstract class GameObjectSystem<T>
{
	public Scene Scene;
	protected GameObjectSystem( Scene scene ) => Scene = scene;
	protected void Listen( Stage stage, int order, Action action, string name ) { }
}
