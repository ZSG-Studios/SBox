// Engine and other-module stand-ins. Only what the compiled host files touch; none of them is under test.
global using Sandbox;
global using DarkRPNext;
global using DarkRPNext.Api;

namespace Sandbox
{
	public record struct Vector3( float x, float y, float z )
	{
		public static Vector3 Zero => default;
		public static Vector3 Left => new( 0, 1, 0 );
		public static Vector3 Right => new( 0, -1, 0 );
		public static Vector3 Forward => new( 1, 0, 0 );
		public static Vector3 Backward => new( -1, 0, 0 );
		public static Vector3 operator *( Vector3 v, float s ) => new( v.x * s, v.y * s, v.z * s );
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
		public bool IsFinite => float.IsFinite( x + y + z );
	}
	public record struct Rotation
	{
		public static Vector3 operator *( Rotation r, Vector3 v ) => v;
		public bool IsFinite => true;
	}
	public record struct Transform( Vector3 Position, Rotation Rotation )
	{
		public bool IsValid => true;
		public void ClearInterpolation() { }
	}
	public struct Ray { }
	public struct Color { }
	[AttributeUsage( AttributeTargets.All )] public sealed class TitleAttribute( string title ) : Attribute { public string Value => title; }

	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game { public static bool IsOnMenu; public static Scene ActiveScene; }
	public static class Time { public static double NowDouble = 100; }
	public static class RealTime { public static double NowDouble = 100; }
	public static class Log
	{
		public static List<string> Warnings = new();
		public static void Warning( string m ) => Warnings.Add( m );
		public static void Info( string m ) { }
	}
	public sealed class Data : DrnStandins.TextFiles
	{
		public override bool DirectoryExists( string p ) => true;
		public override string ReadAllText( string path ) => Files[path];
	}
	public static class FileSystem { public static Data Data = new(); }

	public record struct SteamId( long Value ) { public static implicit operator long( SteamId id ) => id.Value; }
	public sealed class Connection
	{
		public static List<Connection> All = new();
		public static Connection Local;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id { get; } = Guid.NewGuid();
		public SteamId SteamId;
		public string DisplayName = "";
		public bool IsActive = true;
	}
	public static class Rpc
	{
		public static Connection Target;
		public static IDisposable FilterInclude( Connection c ) { Target = c; return new Scope(); }
		private sealed class Scope : IDisposable { public void Dispose() => Target = null; }
	}

	public class Scene
	{
		public bool IsDestroyed, IsEditor;
		public List<object> Components = new();
		public bool IsValid() => true;
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
		public SceneTrace Trace = new();
	}
	public class SceneTrace
	{
		public GameObject Aimed;
		public SceneTrace Ray( Ray r, float d ) => this;
		public SceneTrace IgnoreGameObjectHierarchy( GameObject g ) => this;
		public SceneTrace WithoutTags( string t ) => this;
		public SceneTrace UseHitboxes() => this;
		public SceneTrace Radius( float r ) => this;
		public (bool Hit, GameObject GameObject) Run() => (Aimed is not null, Aimed);
	}
	public class GameObject
	{
		public Scene Scene;
		public bool Active = true, IsDestroyed, IsProxy;
		public Vector3 WorldPosition;
		public Rotation WorldRotation;
		public Transform WorldTransform => new( WorldPosition, WorldRotation );
		public Transform Transform;
		public GameObject Root => this;
		public Player Owner;
		public T GetComponent<T>() where T : class => Owner as T;
		public bool IsAncestor( GameObject o ) => true;
	}
	// Like the engine: asking a missing object whether it is valid answers no.
	public static class Validity { public static bool IsValid( this GameObject g ) => g is { IsDestroyed: false }; }
	public class MapInstance
	{
		public Scene Scene;
		public GameObject GameObject = new();
		public bool Active = true, UseMapFromLaunch = true, IsLoaded = true;
		public string MapName = "thieves.rpdowntown3t";
		public bool IsValid() => true;
	}
	public class SpawnPoint
	{
		public Scene Scene;
		public GameObject GameObject = new();
		public bool Active = true;
		public bool IsValid() => true;
		public static IEnumerable<SpawnPoint> GetAllByPriority( Scene s ) => s.GetAllComponents<SpawnPoint>();
	}
	public class PhysicsBody { public Vector3 Position; public bool IsValid() => true; }
	public class Rigidbody
	{
		public bool Active = true;
		public GameObject GameObject;
		public PhysicsBody PhysicsBody = new();
		public Vector3 Velocity, AngularVelocity;
		public bool IsValid() => true;
	}
	public class PlayerController
	{
		public bool Active = true;
		public GameObject GameObject;
		public Rigidbody Body;
		public Vector3 WishVelocity, GroundVelocity;
		public bool IsValid() => true;
	}
	public class PlayerData { }
	public class Player
	{
		public Player( Connection owner, Scene scene, bool proxy )
		{
			Owner = owner;
			GameObject = new GameObject { Scene = scene, IsProxy = proxy, Owner = this };
			Controller = new PlayerController { GameObject = GameObject, Body = new Rigidbody { GameObject = GameObject } };
		}
		public Connection Owner;
		public Player Network => this;
		public GameObject GameObject;
		public PlayerController Controller;
		public PlayerData PlayerData = new();
		public bool Active = true;
		public float Health = 100;
		public Vector3 WorldPosition { get => GameObject.WorldPosition; set => GameObject.WorldPosition = value; }
		public bool IsValid() => true;
	}
	public class MeleeWeapon
	{
		public float Damage, SwingForce, Range, SwingRadius = 4, SwingDelay = 0.6f, NextFire;
		public int PlainSwings;
		public Scene Scene;
		public Ray AimRay;
		public GameObject AimIgnoreRoot;
		public void SetNextPrimaryFire( float s ) => NextFire = s;
		public virtual void PrimaryAttack() => PlainSwings++;
	}
}

namespace DarkRPNext.Api
{
	public enum CustodyPointPurpose { Detention, Release }
	public readonly record struct CustodyPoint( string PointId, CustodyPointPurpose Purpose, Vector3 Position, Rotation Rotation );
	public static class CustodyPointCatalog
	{
		public static List<CustodyPoint> Points = new();
		public static bool TryDiscover( Scene scene, GameObject root, out IReadOnlyList<CustodyPoint> points ) { points = Points.ToArray(); return true; }
	}
	public enum CustodyOutcome { Detained, Released, Expired }
	public readonly record struct CustodyChanged( long Account, CustodyOutcome Outcome, int DurationSeconds );
}

namespace DarkRPNext
{
	internal static class CustodyEvents
	{
		internal static List<CustodyChanged> Seen = new();
		internal static void Publish( Scene scene, CustodyChanged change ) => Seen.Add( change );
	}
	internal class RpSettings
	{
		internal int MaxInventoryStacks, MaxInventoryUnits;
		internal HashSet<string> Off = new();
		internal bool Enabled( string module ) => !Off.Contains( module );
		internal HashSet<string> OffVehicles = new();
		internal bool VehicleDisabled( string id ) => OffVehicles.Contains( id );
	}
	internal static class RpConfig { internal static RpSettings Current = new(); }
	internal sealed class GovernmentRules { public int ActionRange = 200, ArrestCooldownSeconds = 5, CellCapacity = 2, WarrantDefaultMinutes = 30, WarrantMaxMinutes = 60, BatonStunSeconds = 3; }
	internal sealed class GovernmentConfig { public GovernmentRules Current = new(); }
	internal sealed class CustodyPolicy { public int DurationSeconds = 120; }
	internal sealed class CustodyConfig
	{
		public CustodyPolicy Current = new();
		public bool TryReload( out string error ) { error = null; return true; }
	}
	internal sealed class DrnItem { public string Category; }
	internal static class DrnItemCategories { public const string Consumables = "consumables", Materials = "materials", Weapons = "weapons", Armor = "armor", Gear = "gear", Tools = "tools"; }
	internal static class DrnItems { internal static DrnItem Resolve( string id, bool meal ) => new() { Category = DrnItemCategories.Materials }; }
	internal static class InventoryTransfer { internal const int MaxStacks = 4096; }
}

// The parts of the real GameManager these files call into.
public sealed partial class GameManager
{
	internal static GameManager Current;
	internal Scene Scene;
	internal sealed class Session { public Connection Owner; }
	internal sealed class Profile { public Dictionary<string, int> Inventory = new(); }
	internal sealed class Store { public Dictionary<Guid, Profile> Profiles = new(); public Profile Get( Guid id ) => Profiles.GetValueOrDefault( id ); }

	internal readonly Store Accounts = new();
	internal readonly Dictionary<Guid, Session> sessions = new();
	internal readonly Dictionary<Connection, Player> Pawns = new();
	internal readonly HashSet<Connection> Police = new();
	internal Connection Mayor;
	internal readonly GovernmentConfig governmentConfig = new();
	internal readonly CustodyConfig custodyConfig = new();
	internal long GovernmentUnix = 1_800_000_000;
	internal bool MayDetain = true;
	internal bool InRange { set { foreach ( var p in Pawns.Values.Skip( 1 ) ) p.WorldPosition = value ? default : new Vector3( 5000, 0, 0 ); } }
	internal readonly HashSet<Connection> Staff = new();
	private readonly Dictionary<long, double> lastArrestBy = new();
	internal DrnGovernmentRefusal Arrest( Connection by, Connection on, double now ) { StaffNow = Staff; return ArrestCase( by, on, "handcuffed", now ); }
	internal static HashSet<Connection> StaffNow = new();

	internal readonly List<(Connection To, string Text)> Replies = new();
	internal readonly List<string> Notices = new(), JobAlerts = new();
	internal int StatusPushes;
	internal readonly List<(Guid To, int Seconds)> Stuns = new();
	internal readonly List<(Guid To, Vector3 Position)> OwnerMoves = new();
	internal readonly List<(Guid To, Guid Request, int Used, int Limit, int Units)> Capacity = new();
	internal readonly Dictionary<long, OwnedVehicleBook> Books = new();
	private OwnedVehicleBook OwnedBook( long account ) => account <= 0 ? null : Books.TryGetValue( account, out var b ) ? b : Books[account] = new();
	private static Guid DerivedCarId( Guid receipt ) => receipt;
	private const int OwnedVehicleLimit = 2;

	internal static readonly List<(DrnGovernmentAction Action, Guid Target)> WeaponRequests = new();

	private Func<Connection, bool> CustodyDeputy { get; set; }
	private bool ProfileReady( Connection c ) => sessions.ContainsKey( c.Id );
	private bool IsMayorNow( Connection c ) => c == Mayor;
	private bool IsPoliceOnDuty( Connection c ) => Police.Contains( c );
	private Player FindLivePlayer( Connection c ) => c is not null && Pawns.GetValueOrDefault( c ) is { Health: > 0 } p ? p : null;
	private bool IsCurrentPlayerData( PlayerData data, Connection c ) => true;
	private void Reply( Connection to, string text ) => Replies.Add( (to, text) );
	private void CityNotice( string text, DarkRPNext.Client.DrnNotifyKind kind = default ) => Notices.Add( text );
	private void SendJobAlert( string job, string title, string body ) => JobAlerts.Add( $"{job}|{title}|{body}" );
	private void PushGovernmentStatusToAll() => StatusPushes++;
	private void PushGovernmentStatus( Connection to ) => StatusPushes++;
	private void ReceiveStun( Guid to, int seconds ) => Stuns.Add( (to, seconds) );
	private void ReceiveCustodyMove( Guid to, Vector3 position, Rotation rotation ) => OwnerMoves.Add( (to, position) );
	private void ReceiveInventoryCapacity( Guid to, Guid request, int used, int limit, int units, int unitLimit ) => Capacity.Add( (to, request, used, limit, units) );
	internal static void PoliceWeaponRequest( DrnGovernmentAction action, Guid target, string text ) => WeaponRequests.Add( (action, target) );

	// Admission (authority, policy, both exits) lives in the Preflight and Authority files, which the Gameplay suite covers.
	private bool CustodyParticipantsReady( Connection actor, Connection target, string capability ) => MayDetain;
	private bool CanStartCustody( Connection actor, Connection target, CustodyPolicy policy ) => MayDetain;
	private bool CanReleaseCustody( Connection actor, Connection target ) => Police.Contains( actor );
	private Func<bool> CaptureCustodyMap() => () => true;
	private bool TryCustodyPlacements( out Transform destination, Connection reconnecting = null ) =>
		TryCustodyLocation( CustodyPointPurpose.Detention, out destination );
	private static bool TryStandingLocation( Scene scene, Vector3 position, Rotation rotation, out Transform location )
	{
		location = new Transform( position, rotation );
		return true;
	}
	// A cell's own spot is free only while no detained player stands in it.
	private bool TryPrepareCustody( Connection actor, Connection target, out Transform destination, out int seconds )
	{
		seconds = 120;
		destination = default;
		if ( !MayDetain ) return false;
		foreach ( var point in CustodyPointCatalog.Points.Where( p => p.Purpose == CustodyPointPurpose.Detention ) )
		{
			if ( custodyHeld.Values.Any( h => h.Cell.Position.Distance( point.Position ) <= 96f ) ) continue;
			destination = new Transform( point.Position, point.Rotation );
			return true;
		}
		return false;
	}

	// ---- what the checks call ----
	internal Player Join( long account, string name, bool proxy = true )
	{
		var c = new Connection { SteamId = new SteamId( account ), DisplayName = name };
		Connection.All.Add( c );
		sessions[c.Id] = new() { Owner = c };
		return Pawns[c] = new Player( c, Scene, proxy ) { WorldPosition = new Vector3( 0, 0, 0 ) };
	}
	internal DrnGovernmentRefusal Issue( Connection by, Connection on, string reason, int minutes ) => IssueWarrant( by, on, reason, minutes, out _ );
	internal DrnGovernmentRefusal Revoke( Connection by, Connection on, string text ) => RevokeWarrant( by, on, text, out _ );
	internal DrnWarrantRow[] Wanted => WarrantRows();
	internal void Prune() => PruneWarrants();
	internal DrnGovernmentRefusal Stun( Connection by, Connection on, double now ) => StunPlayer( by, on, now, out _ );
	internal DrnGovernmentRefusal Detain( Connection by, Connection on ) => TryDetainPlayer( by, on, "theft", out _ );
	internal DrnGovernmentRefusal Release( Connection by, Connection on ) => TryReleasePlayer( by, on );
	internal void Tick( double seconds ) { RealTime.NowDouble += seconds; AdvanceCustodyHold(); }
	internal bool SpawnCustody( Connection c, out Transform at ) => TryCustodySpawn( c, out at );
	internal Vector3 CellOf( long account ) => custodyHeld[account].Cell.Position;
	internal void Capacities( Connection c, Guid request ) => SendInventoryCapacity( c, request );
}

// ---- stand-ins for the copied members ----
namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		public static class Server { public static bool HasStaffCapability( Connection c, string id ) => GameManager.StaffNow.Contains( c ); }
		public static class Property
		{
			public static HashSet<Connection> Owners = new();
			public static bool CanUse( Connection c, GameObject door ) => Owners.Contains( c );
			public static bool CanLock( Connection c, GameObject door ) => Owners.Contains( c );
		}
	}
}

namespace DarkRPNext
{
	internal static class DrnActivitiesHost { internal static int Arrests; internal static void Record( Connection c, string metric ) => Arrests++; }
	internal static class DrnActivityMetrics { internal const string Arrest = "arrest"; }
	internal enum OwnedVehicleResult { Applied, Refused, Full, Failed }
	internal enum OwnedVehicleKind { Grant }
	internal static class OwnedVehicleModels { internal static object Find( string id ) => id is "drn.buggy" or "drn.coupe" ? id : null; }
	internal sealed class OwnedVehicleBook
	{
		internal readonly Dictionary<Guid, string> Cars = new();
		internal OwnedVehicleResult Append( OwnedVehicleKind kind, Guid car, string model, Guid receipt, long actor, int limit )
		{
			if ( !Cars.ContainsKey( car ) && Cars.Count >= limit ) return OwnedVehicleResult.Full;
			Cars[car] = model;
			return OwnedVehicleResult.Applied;
		}
	}
	[Flags] internal enum DrnPartyPermission { Doors = 1 }
	internal static class DrnParties
	{
		internal static HashSet<(long Owner, long Guest)> Doors = new();
		internal static bool Allows( long owner, long guest, DrnPartyPermission p ) => Doors.Contains( (owner, guest) );
	}
	internal static class Businesses
	{
		internal static HashSet<Connection> Staff = new();
		internal static bool HasPremisesAccess( Connection c, string group ) => Staff.Contains( c );
	}
	internal enum PropertyLookupStatus { Found, None }
	internal sealed record PropertyGroup( string GroupId );
	internal sealed record PropertyDoorEntry( PropertyGroup Group, string DoorKey = "" );
	internal sealed record PropertyTitleRow( long? Owner );
	internal sealed record PropertyTitleView( PropertyDoorEntry Door, PropertyTitleRow Title );
	internal sealed class PropertyTitleLookup
	{
		internal static PropertyTitleLookup Current;
		internal static PropertyTitleLookup Get( Scene scene ) => Current;
		internal GameObject Door;
		internal long? Owner;
		internal PropertyLookupStatus Lookup( GameObject door, out PropertyTitleView title )
		{
			title = new( new( new( "bldg" ) ), new( Owner ) );
			return door == Door ? PropertyLookupStatus.Found : PropertyLookupStatus.None;
		}
	}
}

// Room rentals (ServerTests/Tenancy covers the rules): no door here is let.
public sealed partial class GameManager
{
	internal void RoomDoorRights( Sandbox.Connection caller, string building, string door, ref bool canUse, ref bool canLock ) { }
}
