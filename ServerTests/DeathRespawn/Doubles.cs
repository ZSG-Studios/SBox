// Engine and other-module stand-ins for the copied death and spawn members. None of them is under test.
global using DarkRPNext;

public static class Extensions { public static bool IsValid( this object o ) => o is GameObject g ? !g.IsDestroyed : o is Component c ? c.GameObject is { IsDestroyed: false } : o is not null; }
public static class Networking { public static bool IsHost = true; }
public static class Assert
{
	public static void True( bool ok, string why = "" ) { if ( !ok ) throw new Exception( "assert: " + why ); }
	public static void NotNull( object o, string why = "" ) => True( o is not null, why );
}
public static class Log { public static readonly List<string> Lines = new(); public static void Info( string s ) => Lines.Add( s ); public static void Warning( string s ) => Lines.Add( "Warning " + s ); }
public readonly record struct Vector3( float x, float y, float z );
public readonly record struct Rotation( float Degrees ) { public static Rotation FromYaw( float yaw ) => new( yaw ); public float Yaw() => Degrees; }
public readonly record struct Transform( Vector3 Position, Rotation Rotation ) { public Transform WithScale( float s ) => this; }
public struct SteamIdDouble { public long Value; }
public sealed class Connection
{
	public static List<Connection> All = new();
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	public Guid Id = Guid.NewGuid();
	public SteamIdDouble SteamId;
	public string DisplayName = "";
	public bool IsActive = true;
	public PlayerData Data;
	public Connection( long account, string name ) { SteamId = new() { Value = account }; DisplayName = name; }
}
public static class Rpc { public static Connection Caller; }
public sealed class NetworkDouble { public Connection Owner; }
public sealed class Scene
{
	public readonly List<GameObject> Objects = new();
	public readonly List<Component.IDamageable.IEvents> Damage = new();
	public bool IsValid() => true;
	public IEnumerable<T> GetAll<T>() where T : Component => Objects.Where( o => !o.IsDestroyed ).SelectMany( o => o.Parts ).OfType<T>();
	public IEnumerable<T> GetAllComponents<T>() where T : Component => GetAll<T>();
	public void RunEvent<T>( Action<T> call ) where T : class { foreach ( var listener in Damage.OfType<T>() ) call( listener ); }
}
public static class Game { public static Scene ActiveScene; }
public sealed class CloneConfig { public string Name; public bool StartEnabled; public Transform Transform; }
public sealed class ComponentList( GameObject owner )
{
	public T Get<T>( bool includeDisabled = false ) where T : Component => owner.Parts.OfType<T>().FirstOrDefault();
	public T Create<T>() where T : Component, new() => owner.Add( new T() );
}
public sealed class GameObject
{
	public readonly List<Component> Parts = new();
	public readonly NetworkDouble Network = new();
	public ComponentList Components;
	public bool IsDestroyed;
	public string Name;
	public Transform Transform;
	public Scene Scene;
	public GameObject( bool enabled = true, string name = "" ) { Components = new( this ); Name = name; Scene = Game.ActiveScene; Scene.Objects.Add( this ); }
	public T Add<T>( T part ) where T : Component { part.GameObject = this; Parts.Add( part ); return part; }
	public bool NetworkSpawn( Connection owner ) { Network.Owner = owner; return true; }
	public void Destroy() => IsDestroyed = true;
	public static GameObject Clone( string prefab, CloneConfig config )
	{
		var go = new GameObject( config.StartEnabled, config.Name ) { Transform = config.Transform };
		go.Add( new Player { WorldPosition = config.Transform.Position, WorldRotation = config.Transform.Rotation } );
		return go;
	}
}
public class Component
{
	public GameObject GameObject;
	public NetworkDouble Network => GameObject.Network;
	public Scene Scene => GameObject.Scene;
	public Vector3 WorldPosition;
	public Rotation WorldRotation;
	public ComponentList Components => GameObject.Components;
	public bool IsProxy;
	public T GetComponent<T>() where T : Component => GameObject.Components.Get<T>();
	public interface IDamageable
	{
		public sealed class DeathEvent { public GameObject Victim; public DamageInfo DamageInfo; public GameObject Instigator; }
		public interface IEvents { void OnDied( DeathEvent e ); }
	}
}
public sealed class DamageInfo { public object Weapon; public object Tags; }
public sealed class PlayerInventory : Component { public bool Holstered; public void ForceHolster() => Holstered = true; }
public static class RagdollPush { public static object FromDamage( DamageInfo d, GameObject go ) => null; }
public sealed class PlayerDiedParams { public GameObject Instigator; public object Weapon; public object Tags; }
public sealed partial class Player : Component
{
	public PlayerData PlayerData;
	public float Health = 100, MaxHealth = 100;
	public bool IsLocalPlayer => false;
	void Flatline() { }
	void NotifyDeath( PlayerDiedParams p ) { }
	void CreateRagdoll( object push ) { }
	public void Die() { Health = 0; Kill( new DamageInfo(), null, createRagdoll: true ); }
}
public sealed class PlayerData : Component
{
	public string LastLoadout;
	public static PlayerData For( Connection c ) => c?.Data;
}
public sealed class PlayerRespawnEvent { public PlayerData PlayerData; public Transform SpawnLocation; public bool Cancelled; }
public struct TimeSince
{
	public static double Now;
	private double start;
	public static implicit operator TimeSince( float ago ) => new() { start = Now - ago };
	public static implicit operator float( TimeSince since ) => (float)(Now - since.start);
}
public static class Input { public static readonly HashSet<string> Down = new(); public static bool Pressed( string action ) => Down.Contains( action ); }
public class ObserverBase : Component { protected virtual void OnUpdate() { } }
internal sealed partial class PlayerObserver : ObserverBase
{
	TimeSince timeSinceStarted = 0f;
	public void Update() => OnUpdate();

}
public static class Global
{
	public interface IPlayerEvents
	{
		public static readonly List<IPlayerEvents> Listeners = new();
		static void Post( Action<IPlayerEvents> call ) { foreach ( var l in Listeners.ToArray() ) call( l ); }
		void OnPlayerRespawning( PlayerRespawnEvent e ) { }
		void OnPlayerSpawned( Player player ) { }
	}
}
public static class Local
{
	public interface IPlayerEvents
	{
		static void PostToGameObject( GameObject go, Action<IPlayerEvents> call ) { }
		void OnSpawned() { }
		void OnDied( PlayerDiedParams p ) { }
	}
}
public enum Stage { StartUpdate }
public abstract class GameObjectSystem<T>
{
	public Scene Scene;
	protected GameObjectSystem( Scene scene ) => Scene = scene;
	protected void Listen( Stage stage, int order, Action action, string name ) { }
}

public sealed partial class GameManager : Global.IPlayerEvents
{
	public static GameManager Current;
	public Scene Scene;
	public static readonly Vector3 CityHall = new( 0, 0, 0 ), JobPoint = new( 500, 0, 0 ), Cell = new( -900, 0, 0 );

	// Roleplay hook surroundings.
	public readonly HashSet<Connection> Profiles = new();
	public readonly HashSet<Connection> Detained = new();
	public bool HasJobPoint;
	private Vector3? _lastSpawnPosition;
	private bool OwnsActiveScene() => Game.ActiveScene == Scene;
	private bool ProfileReady( Connection c ) => Profiles.Contains( c );
	private void FilterRememberedLoadout( Connection owner, PlayerData data ) { }
	private Transform FindSpawnLocation() => new( CityHall, default );
	private bool TryJobSpawnLocation( Connection owner, out Transform location ) { location = new( JobPoint, default ); return HasJobPoint; }
	private bool TryCustodySpawn( Connection owner, out Transform location ) { location = new( Cell, default ); return Detained.Contains( owner ); }
	partial void CustodySpawnAt( Connection owner, ref bool placed, ref Transform location );
	partial void ReviveAtBody( Connection owner, ref bool revive );

	// Medical surroundings. The book, the hold and the revive are the real ones.
	internal readonly MedicalBook medicalBook = new();
	private readonly Dictionary<long, MedicalReviveSpot> medicalRevives = new();
	public static double Clock = 1000;
	private static double MedicalNow => Clock;
	private static long MedicalAccount( Connection c ) => c?.SteamId.Value ?? 0;
	internal IMedicalBackend MedicalHost = new IMedicalBackend();
	public bool CanCall = true;
	private IEnumerable<Connection> MedicalResponders( IMedicalBackend b ) => Array.Empty<Connection>();
	private HashSet<long> MedicalStandInResponderSet() => CanCall ? new() { 1 } : new();
	private bool MedicalCanCall( IMedicalBackend b, bool staffOnDuty, out bool npcCrew ) { npcCrew = false; return CanCall && staffOnDuty; }
	private void MedicalPushAll( IMedicalBackend b, bool force ) { }
	private void MedicalNotify( Connection c, string icon, string text ) { }
	private Player MedicalPawn( Connection c ) => FindLivePlayer( c );
	internal void AdvanceMedical() { }
	public void Revive( Connection patient ) => MedicalRevive( MedicalHost, patient, medicalBook.Get( patient.SteamId.Value ) );
	public void Ask( Connection c ) { Rpc.Caller = c; RequestRespawn(); }
	public Player Live( Connection c ) => Scene.GetAll<Player>().SingleOrDefault( p => p.Network.Owner == c );
}

namespace DarkRPNext
{
	internal sealed class MedicalTuning { public bool Enabled = true; public int HoldSeconds = 30, ReviveWindowSeconds = 120, ReviveHealth = 40; public string EmsBusiness = "drn.ems"; }
	internal sealed class IMedicalBackend { public MedicalTuning Tuning = new(); }
}
