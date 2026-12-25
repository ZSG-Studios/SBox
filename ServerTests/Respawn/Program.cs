global using static Stand;
using DarkRPNext;

var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool ok, string what ) { if ( !ok ) throw new Exception( "FAILED: " + what ); checks++; }

	var game = new GameManager();
	var actor = new Connection { DisplayName = "Pat", SteamId = new SteamId( 7 ) };
	Connection.All.Add( actor );
	var data = new PlayerData { Network = new( actor ), Scene = game.Scene };
	PlayerData.All.Add( data );
	List<Player> Pawns() => game.Scene.GetAll<Player>().Where( x => !x.GameObject.IsDestroyed ).ToList();
	List<PlayerObserver> Observers() => game.Scene.GetAllComponents<PlayerObserver>().Where( x => !x.GameObject.IsDestroyed ).ToList();
	// A death leaves no pawn and one observer, which asks to respawn every few seconds.
	void Die()
	{
		var pawn = Pawns().Single();
		game.MedicalDied( new( pawn.GameObject ) );
		pawn.GameObject.Destroy();
		game.Scene.Add( new PlayerObserver { Network = new( actor ) } );
	}
	void Ask() { Rpc.Caller = actor; game.RequestRespawn(); }

	Ask();
	Check( Pawns().Count == 1, "a first spawn" );
	Die();
	var spawns = game.Spawns;
	game.Now += 1; Ask();
	game.Now += 18.9; Ask();
	Check( Pawns().Count == 0 && game.Spawns == spawns && Observers().Count == 1, "held for the whole delay: no pawn and the observer stays" );
	game.Now += 0.2; Ask();
	Check( Pawns().Count == 1 && game.Spawns == spawns + 1 && Observers().Count == 0, "after the delay: exactly one new pawn, observer gone" );
	Ask(); Ask();
	Check( Pawns().Count == 1 && game.Spawns == spawns + 1, "asking again spawns nothing" );
	Check( !game.Book.Holds( 7, game.Now ), "and they are no longer a patient" );

	// Respawn now.
	Die(); spawns = game.Spawns;
	game.GiveUp( actor );
	Check( Pawns().Count == 1 && game.Spawns == spawns + 1 && Observers().Count == 0, "Respawn now: one pawn at once" );
	Check( game.GiveUp( actor ) == DrnMedicalRefusal.NotDown && game.Spawns == spawns + 1, "Respawn now while alive is refused" );

	// An open EMS call keeps holding past the delay, until the window ends.
	Die(); spawns = game.Spawns;
	Check( game.Book.Call( 7, game.Now, 0, false, true, 0, 60, out _ ) == DrnMedicalRefusal.None, "a call is placed" );
	game.Now += 21; Ask();
	Check( Pawns().Count == 0 && game.Spawns == spawns, "an open call still holds after the delay" );
	game.Now += 300; Ask();
	Check( Pawns().Count == 1 && game.Spawns == spawns + 1, "the window ending releases it" );

	// A paid revive: one pawn at the body with revive health.
	Die(); spawns = game.Spawns;
	game.Revive( 7, new Vector3( 5, 6, 7 ), 40 );
	Ask();
	var revived = Pawns().Single();
	Check( game.Spawns == spawns + 1 && revived.At.Position == new Vector3( 5, 6, 7 ) && revived.Health == 40 && Observers().Count == 0,
		"a revive spawns once, at the body, with revive health" );

	Console.WriteLine( $"Passed {checks} respawn checks." );
} );

public static class Stand
{
	public static bool IsValid( this IValid x ) => x is not null && x.Valid;
}
public interface IValid { bool Valid { get; } }
public readonly record struct SteamId( long Value );
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId;
	public string DisplayName;
}
public readonly record struct Vector3( float x, float y, float z );
public readonly record struct Rotation( float Angle ) { public static Rotation FromYaw( float yaw ) => new( yaw ); public float Yaw() => Angle; }
public readonly record struct Transform( Vector3 Position, Rotation Rotation = default ) { public Transform WithScale( float scale ) => this; }
public sealed record Network( Connection Owner );
public sealed class Scene : IValid
{
	public bool Valid => true;
	private readonly List<object> all = new();
	public void Add( object x ) => all.Add( x );
	public IEnumerable<T> GetAll<T>() => all.OfType<T>().ToArray();
	public IEnumerable<T> GetAllComponents<T>() => GetAll<T>();
}
public static class Game { public static Scene ActiveScene; }
public sealed class CloneConfig { public string Name; public bool StartEnabled; public Transform Transform; }
public sealed class GameObject : IValid
{
	public bool IsDestroyed;
	public bool Valid => !IsDestroyed;
	public Player Player;
	public Holder Components => new( this );
	public static GameObject Clone( string prefab, CloneConfig config )
	{
		var go = new GameObject();
		go.Player = new Player { GameObject = go, At = config.Transform, Scene = Game.ActiveScene };
		return go;
	}
	public bool NetworkSpawn( Connection owner ) { Player.Network = new( owner ); Game.ActiveScene.Add( Player ); return true; }
	public void Destroy() => IsDestroyed = true;
}
public readonly record struct Holder( GameObject Go ) { public T Get<T>( bool includeDisabled = false ) where T : class => Go.Player as T; }
public sealed class Player : IValid
{
	public bool Valid => !GameObject.IsDestroyed;
	public GameObject GameObject;
	public Scene Scene;
	public Network Network;
	public PlayerData PlayerData;
	public Transform At;
	public bool Active = true;
	public float Health = 100, MaxHealth = 100;
	public Vector3 WorldPosition => At.Position;
	public Rotation WorldRotation => At.Rotation;
}
public sealed class PlayerData : IValid
{
	public static readonly List<PlayerData> All = new();
	public bool Valid => true;
	public GameObject GameObject = new();
	public Scene Scene;
	public Network Network;
	public static PlayerData For( Connection c ) => All.FirstOrDefault( x => x.Network.Owner == c );
}
public sealed class PlayerObserver
{
	public Network Network;
	public GameObject GameObject = new();
}
public sealed class PlayerRespawnEvent { public PlayerData PlayerData; public Transform SpawnLocation; public bool Cancelled; }
public static class Networking { public static bool IsHost = true; }
public static class Rpc { public static Connection Caller; }
public static class Assert
{
	public static void NotNull( object x, string message ) { if ( x is null ) throw new Exception( message ); }
	public static void True( bool x, string message ) { if ( !x ) throw new Exception( message ); }
}
public static class Component { public static class IDamageable { public sealed record DeathEvent( GameObject Victim ); } }
public static class Global
{
	public static class IPlayerEvents
	{
		public static GameManager Listener;
		public static void Post( Action<GameManager> call ) => call( Listener );
	}
}
public static class Local
{
	public static class IPlayerEvents
	{
		public interface IEvents { void OnSpawned(); }
		private sealed class None : IEvents { public void OnSpawned() { } }
		public static void PostToGameObject( GameObject go, Action<IEvents> call ) => call( new None() );
	}
}
public sealed class Tuning { public bool Enabled = true; public int HoldSeconds = 20, ReviveWindowSeconds = 300; }
public sealed class Backend { public Tuning Tuning = new(); }

public sealed partial class GameManager
{
	public Scene Scene = new();
	public int Spawns;
	public double Now = 1000;
	public GameManager() { Game.ActiveScene = Scene; Global.IPlayerEvents.Listener = this; }

	private readonly MedicalBook medicalBook = new();
	private readonly Dictionary<long, MedicalReviveSpot> medicalRevives = new();
	private readonly Backend backend = new();
	private Backend MedicalHost => backend;
	private double MedicalNow => Now;
	internal MedicalBook Book => medicalBook;
	public void Revive( long account, Vector3 at, float health ) => medicalRevives[account] = new MedicalReviveSpot { Position = at, Health = (int)health, Yaw = 0, Until = Now + 10 };
	public DrnMedicalRefusal GiveUp( Connection c ) => MedicalGiveUp( c ).Item1;

	private Transform FindSpawnLocation() => new( new Vector3( 0, 0, 0 ) );
	private void OnPlayerRespawning( PlayerRespawnEvent e ) => MedicalRespawning( e );
	private void OnPlayerSpawned( Player player ) { Spawns++; MedicalSpawned( player ); }

	private static long MedicalAccount( Connection c ) => c?.SteamId.Value ?? 0;
	private static Connection MedicalConnection( long account ) => Connection.All.FirstOrDefault( c => c.SteamId.Value == account );
	private void MedicalNotify( Connection to, string icon, string text ) { }
	private void MedicalPushAll( Backend b, bool force ) { }
	private IEnumerable<Connection> MedicalResponders( Backend b ) => Array.Empty<Connection>();
	private HashSet<long> MedicalStandInResponderSet() => new() { 1 };
	private bool MedicalCanCall( Backend b, bool responders, out int fee ) { fee = 0; return true; }
}

// The request id is set by the game's medical flow, which this suite does not compile.
internal static class UnsentOffer { internal static MedicalOffer New() => new() { Request = default }; }
