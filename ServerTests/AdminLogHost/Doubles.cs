// Engine and city stand-ins: only what the log code, the read budget, DrnBuildLifetime and the copied handler touch.
global using Sandbox;
global using DarkRPNext;
global using DarkRPNext.Api;

namespace Sandbox
{
	public class HideAttribute : Attribute { }
	public enum NetFlags { HostOnly, OwnerOnly }
	[AttributeUsage( AttributeTargets.Method )] public class RpcHostAttribute : Attribute { }

	public static class Rpc
	{
		public class HostAttribute : Attribute { }
		public class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags = default ) { } }
		public static Connection Caller;
		public static IDisposable FilterInclude( Connection c ) => new Scope();
		private sealed class Scope : IDisposable { public void Dispose() { } }
	}

	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; public static bool IsActive = true; }
	public static class Game { public static bool IsOnMenu; }
	public static class Clock { public static double Now = 1000; }
	public static class RealTime { public static double NowDouble => Clock.Now; }
	public static class Time { public static double NowDouble => Clock.Now; }

	public struct RealTimeSince
	{
		private double at;
		public static implicit operator float( RealTimeSince s ) => (float)(Clock.Now - s.at);
		public static implicit operator RealTimeSince( float age ) => new() { at = Clock.Now - age };
	}

	public static class Log
	{
		public static readonly List<string> Lines = new();
		public static void Warning( string text ) => Lines.Add( text );
		public static void Info( string text ) { }
	}

	public static class GameTask
	{
		public static Task RunInThreadAsync( Action work ) { work(); return Task.CompletedTask; }
	}

	public static class FileSystem { public static DataFiles Data { get; } = new(); }

	public sealed class DataFiles : DrnStandins.ByteFiles
	{
		public override string ReadAllText( string path ) => System.Text.Encoding.UTF8.GetString( Files[path] );
		public void Put( string path, string text ) => Files[path] = System.Text.Encoding.UTF8.GetBytes( text );
	}

	public record struct Vector3( float x, float y, float z )
	{
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator *( Vector3 a, float f ) => new( a.x * f, a.y * f, a.z * f );
	}

	public struct Transform { public Vector3 Position; public Vector3 Forward => new( 1, 0, 0 ); }

	public readonly record struct SteamId( ulong Value );

	public sealed class Connection
	{
		public static readonly List<Connection> All = new();
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public static Connection Local => null;
		public Guid Id { get; } = Guid.NewGuid();
		public SteamId SteamId { get; init; }
		public bool IsHost { get; init; }
		public string DisplayName { get; set; }
		public bool IsActive => All.Contains( this );
	}

	public sealed class Network { public Connection Owner; }

	public class GameObject
	{
		private static int next;
		public Guid Id { get; } = new( ++next, 0, 0, new byte[8] );
		public string Name = "";
		public Vector3 WorldPosition;
		public bool IsDestroyed;
		public GameObject Root => this;
		public readonly List<object> Components = new();
		public T GetComponent<T>() where T : class => Components.OfType<T>().FirstOrDefault();
		public T Add<T>( T c ) where T : Component { c.GameObject = this; Components.Add( c ); return c; }
	}

	public static class Valid
	{
		public static bool IsValid( this GameObject go ) => go is not null && !go.IsDestroyed;
		public static bool IsValid( this Component c ) => c is not null && c.GameObject.IsValid();
		public static bool IsValid( this Scene s ) => s is not null;
	}

	[Flags] public enum ComponentFlags { NotNetworked = 1, NotSaved = 2, NotCloned = 4, Hidden = 8 }

	public class Collision { }

	public class Component
	{
		public GameObject GameObject;
		public ComponentFlags Flags;
		public Scene Scene => Scene.Current;
		public Vector3 WorldPosition => GameObject.WorldPosition;
		public Network Network = new();
		protected virtual void OnAwake() { }
		protected virtual void OnDestroy() { }
		public T GetComponent<T>() where T : class => GameObject.GetComponent<T>();
		public interface ICollisionListener { void OnCollisionStart( Collision collision ) { } }
	}

	public sealed class Ownable : Component { public Connection Owner; }

	public sealed class Player : Component
	{
		public float Health = 100, Armour;
		public static Player FindForConnection( Connection c ) =>
			Scene.Current.Objects.Select( o => o.GetComponent<Player>() ).FirstOrDefault( p => p?.Network.Owner == c );
		public Transform EyeTransform => new() { Position = GameObject.WorldPosition };
		public bool IsNoclipping;
		public PlayerData PlayerData = new();
		// Stands in for being parented under a car seat.
		public FourWheelVehicle Car;
		public T GetComponentInParent<T>() where T : class => Car as T;
	}

	public sealed class PlayerData : Component { public bool IsGodMode; public string PublicJobId = ""; }
	public sealed class Weapon : Component { }
	public sealed class PlayerInventory : Component { public Weapon ActiveWeapon; }

	public sealed class HttpReply : IDisposable { public bool IsSuccessStatusCode => true; public int StatusCode => 200; public void Dispose() { } }

	public static class Http
	{
		public static readonly List<(string Url, string Body)> Sent = new();
		public static string CreateJsonContent( object body ) => System.Text.Json.JsonSerializer.Serialize( body );
		public static Task<HttpReply> RequestAsync( string url, string method, string body ) { Sent.Add( (url, body) ); return Task.FromResult( new HttpReply() ); }
	}

	public sealed class VehicleSeat : Component
	{
		public Player Occupant;
		public Player GetOccupant() => Occupant;
	}
	public sealed class FourWheelVehicle : Component { public VehicleSeat Seat; }

	public class CleanupEvent
	{
		public Connection Client;
		public List<GameObject> Objects;
	}
	public interface ICleanupEvents { void OnCleaningUp( CleanupEvent e ) { } }

	public struct GrabState
	{
		public bool Active;
		public GameObject GameObject;
		public bool IsValid() => GameObject.IsValid();
	}

	public sealed class Physgun : Component { public GrabState _state; }

	public struct TraceResult { public bool Hit; public GameObject GameObject; }

	public sealed class SceneTrace
	{
		public GameObject Aimed;
		public SceneTrace Ray( Vector3 from, Vector3 to ) => this;
		public SceneTrace IgnoreGameObjectHierarchy( GameObject go ) => this;
		public TraceResult Run() => new() { Hit = Aimed is not null, GameObject = Aimed };
	}

	public sealed class Scene
	{
		public bool IsDestroyed;
		public static Scene Current = new();
		public readonly List<GameObject> Objects = new();
		public SceneTrace Trace { get; } = new();
		public IEnumerable<T> GetAllComponents<T>() where T : class => Objects.SelectMany( o => o.Components.OfType<T>() ).ToArray();
	}

	public enum Stage { StartUpdate }

	public class GameObjectSystem
	{
		public Scene Scene { get; }
		public Action Ticking;
		protected GameObjectSystem( Scene scene ) => Scene = scene;
		protected void Listen( Stage stage, int order, Action work, string name ) => Ticking = work;
		public virtual void Dispose() { }
	}

	public class GameObjectSystem<T> : GameObjectSystem where T : GameObjectSystem
	{
		public static T Current;
		protected GameObjectSystem( Scene scene ) : base( scene ) => Current = (T)(GameObjectSystem)this;
	}

	// ---- what Sandbox raises ----

	public class DamageInfo { public GameObject Attacker; }
	public class Tags { public List<string> Values = new(); public IEnumerable<string> TryGetAll() => Values; }
	public class PlayerDamageParams { public GameObject Instigator, Weapon; public float DamageTaken; }
	public class PlayerDiedParams { public GameObject Instigator, Weapon; public Tags Tags; }
	public class UndoEvent { public Connection Client; public string Name; public List<GameObject> Objects; }
	public class AdminActionEvent { public string Action, Setting, Value; public Connection Caller; public SteamId SteamId; }
	public class ChatMessageEvent { public Connection Sender; public string Message; }
	public interface IChatEvent { void OnChatMessage( ChatMessageEvent message ); }

	public interface IToolActionEvents
	{
		public class ActionData { public Connection Player; }
		public class PostActionData { public Connection Player; public object Tool; public string Input; public List<GameObject> CreatedObjects; }
		void OnToolAction( ActionData e );
		void OnPostToolAction( PostActionData e );
	}

	public interface IPhysgunEvent
	{
		public class GrabEvent { public Connection Grabber; public bool Cancelled; }
		void OnPhysgunGrab( GrabEvent e );
	}

	public class PlayerCarryEvent { public bool Cancelled; public Player Player; }
	public interface ICarryEvent { void OnCarryGrab( PlayerCarryEvent e ); }

	public interface ISpawner { string DisplayName { get; } string FullIdent { get; } }

	public static class Global
	{
		public interface IConnectionEvents { void OnPlayerJoined( PlayerData data ); void OnPlayerLeft( PlayerData data ); }
		public interface IPlayerEvents
		{
			void OnPlayerSpawned( Player player );
			void OnPlayerDamage( Player player, PlayerDamageParams args );
			void OnPlayerDied( Player player, PlayerDiedParams args );
		}
		public interface ISpawnEvents
		{
			public class PostSpawnData { public Connection Player; public ISpawner Spawner; public List<GameObject> Objects; public Transform Transform; }
			void OnPostSpawn( PostSpawnData e );
		}
		public interface IUndoEvents { void OnUndone( UndoEvent e ); }
		public interface IAdminEvents { void OnAdminActionDone( AdminActionEvent e ); }
	}
}

namespace DarkRPNext.Api
{
	public sealed record JobChange( long Account, string PreviousJobId, string CurrentJobId );
	public sealed record CustodyChange( long Account, string Outcome, int DurationSeconds );

	public static class Rp
	{
		public static class CityOffice
		{
			public static Action<long, long> Mayor;
			public static IDisposable ObserveMayor( Action<long, long> seen ) { Mayor = seen; return null; }
		}

		public static class Server
		{
			public static Action<JobChange> Jobs;
			public static Action<CustodyChange> Custody;
			public static bool TryObserveJobChanges( Scene scene, string id, int order, Action<JobChange> seen, out IDisposable subscription )
			{ Jobs = seen; subscription = null; return true; }
			public static bool TryObserveCustodyChanges( Scene scene, string id, int order, Action<CustodyChange> seen, out IDisposable subscription )
			{ Custody = seen; subscription = null; return true; }
		}
	}
}

namespace DarkRPNext
{
	public enum DrnBankAction { Deposit }
	public enum DrnBankRefusal { None, TooFar }
	public enum DrnBusinessAction { Overview, Log, Directory, BudgetLog, Services, Openings, FoundOptions, Contracts, Applications, Hire }
	public enum DrnBusinessRefusal { None, NotOwner }
	public enum DrnGovernmentAction : byte { Status, EnactLaw, RepealLaw, DemoteVote, IssueWarrant, EndEmergency }
	public enum DrnGovernmentRefusal { None, Disabled, Unavailable, NotMayor }
	public enum DrnItemDropRefusal { None, Blocked }
	public enum DrnServiceAction { Request }
	public enum DrnServiceRefusal { None, Busy }
	public enum DrnStoreRefusal { None, Busy, Closed }
	public enum PropertyMarketReason { None, TooPoor }
	public enum DrnPartyAction { State, Invite }
	public enum DrnPartyPermission { None }
	public enum DrnPartyRefusal { None, Full }
	public enum DrnCommsAction { Send, LetterPost, LetterHand, Channel, BoardPost, Block, Unblock, Read }
	public enum DrnChannel { Team, Party, Business }
	public enum DrnCommsRefusal { None, Blocked }
	public enum DrnBuildRefusal { BurstLimit }
	public enum DrnMedicalAction { Open, Treat, Calls }
	public enum DrnMedicalRefusal { None, Busy, Disabled }

	public static class DrnStaffCapability
	{
		public const string Logs = "drn.logs.read", LogMessages = "drn.logs.messages", Audit = "drn.audit.read";
	}

	public sealed class StaffAccess
	{
		public static readonly StaffAccess Instance = new();
		public readonly Dictionary<Connection, HashSet<string>> Grants = new();
		public static StaffAccess Get( Scene scene ) => Instance;
		public bool Has( Connection actor, string capability ) => Grants.TryGetValue( actor, out var held ) && held.Contains( capability );
	}

	internal static partial class StaffAudit
	{
		public static readonly List<string> Actions = new();
		static partial void Mirror( Connection actor, string action, string target, string detail, bool ok );
		internal static void Write( Connection actor, string action, string target, string detail, bool ok )
		{
			Actions.Add( action );
			Mirror( actor, action, target, detail, ok );
		}
	}

	public static partial class DrnBuildRefusals
	{
		static partial void LogRefusal( Connection actor, DrnBuildRefusal reason );
		public static void Refuse( Connection actor, DrnBuildRefusal reason ) => LogRefusal( actor, reason );
	}

	internal static partial class DrnCommandRegistry
	{
		static partial void LogCommand( Connection caller, string name, IReadOnlyList<string> arguments );
		public static void Run( Connection caller, string name, params string[] arguments ) => LogCommand( caller, name, arguments );
	}

	public sealed partial class DrnCommsHost
	{
		public static readonly List<(Connection To, string Text)> Notices = new();
		public static void Notice( Connection to, string icon, string text, int value, int seconds ) => Notices.Add( (to, text) );
		static partial void LogComms( Connection caller, DrnCommsAction kind, long player, int value, string text, string subject, string body, DrnCommsRefusal refusal );
		static partial void LogLetter( Connection sender, long to, string subject, string body, DrnCommsRefusal refusal );
		static partial void LogEvent( string title, string body );
		public static void Done( Connection caller, DrnCommsAction kind, long player, int value, string subject, string body ) =>
			LogComms( caller, kind, player, value, "", subject, body, DrnCommsRefusal.None );
		public static void Letter( Connection sender, long to, string subject, string body ) => LogLetter( sender, to, subject, body, DrnCommsRefusal.None );
		public static void City( string title, string body ) => LogEvent( title, body );
	}

	public sealed partial class DrnBuildLifetime { }

	public sealed class BuildLedger
	{
		public static readonly BuildLedger Instance = new();
		public static Action<Connection> HandlingRefused;
		public bool Allow;
		public static BuildLedger Get( Scene scene ) => Instance;
		public bool MayHandle( GameObject go, Connection actor ) => Allow;
		public void RootGone( GameObject go ) { }
	}

	internal sealed partial class DowntownDoor
	{
		public GameObject GameObject = new() { Name = "Door 4" };
		partial void LogKeypad( Connection caller, string action );
		partial void LogKeys( Connection caller, bool locked );
		public void Keys( Connection caller, bool locked ) => LogKeys( caller, locked );
		public void Keypad( Connection caller, string action ) => LogKeypad( caller, action );
	}

	internal sealed partial class DowntownGlass
	{
		public GameObject GameObject = new() { Name = "Window 2" };
		public Vector3 WorldPosition => GameObject.WorldPosition;
		partial void LogBroken( in DamageInfo damage );
		public void Break( DamageInfo damage ) => LogBroken( damage );
	}

	internal sealed partial class GarageBindings
	{
		static partial void LogVehiclePass( Connection owner, long guest, int minutes );
		public static void Share( Connection owner, long guest ) => LogVehiclePass( owner, guest, 10 );
	}

	public sealed partial class DrnStaffAdmin
	{
		static partial void LogStaffPace( Connection actor );
		public static void TooFast( Connection actor ) => LogStaffPace( actor );
	}

	internal abstract partial class ProfileJournal
	{
		internal sealed class Entry
		{
			public int Version, Credit, Balance;
			public int? CashKind, Amount, Fee, Debit, Cash;
			public string ProductId, Items;
			public long Account;
			public Guid Receipt = Guid.NewGuid();
		}
		internal sealed class LinkedIntent
		{
			public BusinessMove Business;
			public Transfer Pair;
			public Leg[] Legs = [];
			public Guid Receipt = Guid.NewGuid();
		}
		internal sealed record BusinessMove( long Actor, string Business, int Kind );
		internal sealed record Side( long Account );
		internal sealed record Leg( Side Before, int Delta, bool Cash );
		internal sealed record Change( Side Before, int Delta );
		internal sealed record Transfer( Change Debit, Change Credit, bool Cash );
		partial void LogRow( Entry entry );
		partial void LogLinked( LinkedIntent pair );
		internal enum CashKinds : byte { Opening = 1, Deposit = 2, Withdraw = 3, DeathDrop = 4, Pickup = 5 }
		internal sealed class Instance : ProfileJournal
		{
			public new void Row( Entry e ) => LogRow( e );
			public new void Linked( LinkedIntent p ) => LogLinked( p );
		}
	}

	public sealed class CharacterNames
	{
		public readonly Dictionary<Guid, string> Names = new();
		public string Get( Guid id ) => Names.GetValueOrDefault( id );
	}

	public sealed record OwnedCar( GameObject Root, long Account );

	public static class DrnGovernmentText { public static string Reason( DrnGovernmentRefusal refusal ) => refusal.ToString(); }
	public static class DrnGovernmentWire { public static string Clean( string text, int max ) => text ?? ""; }
}

public sealed partial class GameManager
{
	public static GameManager Current = new();
	// The kill message's name for a weapon; no rocket blasts here.
	internal static string KillWeaponName( GameObject weapon ) => weapon.IsValid() ? weapon.Name : "";
	public readonly CharacterNames characterNames = new();
	public readonly Dictionary<Guid, OwnedCar> ownedOut = new();
	internal sealed class Session { public double NextRequest; }
	internal sealed class Governance { public bool Enabled { get; set; } = true; public Governance Current => this; }
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Governance governmentConfig = new();
	private const char GovernmentNameSeparator = '\u001f';
	public DrnGovernmentRefusal NextAnswer;

	partial void LogRoom( string action, long actor, long target, string detail );
	public readonly Dictionary<Guid, string> Jobs = new();
	internal string LoggedJob( Connection who ) => Jobs.GetValueOrDefault( who.Id );

	// The owners declare these in their own files.
	partial void LogCashPickup( Connection caller, long from, int amount, Vector3 at );
	partial void LogItemPickup( Connection caller, long from, string product, int quantity, Vector3 at );
	partial void LogPropShare( Connection actor, Connection peer, string right, bool allow, GameObject prop );
	public void PickedUpAndShared( Connection actor, Connection other, GameObject prop )
	{
		LogCashPickup( actor, (long)other.SteamId.Value, 40, prop.WorldPosition );
		LogItemPickup( actor, (long)other.SteamId.Value, "crate", 3, prop.WorldPosition );
		LogPropShare( other, actor, "collisions", true, prop );
		LogPropShare( other, null, "clear", false, prop );
	}

	private bool GovernmentHostReady() => true;
	private bool ProfileReady( Connection c ) { sessions.TryAdd( c.Id, new Session() ); return true; }
	private void EnsureGovernment() { }
	private void Reply( Connection to, string text ) { }
	private object BuildGovernmentStatus( Connection c ) => null;
	private string[] GovernmentStatusLines( object status ) => [];
	private Connection FindCitizen( string name ) => Connection.All.FirstOrDefault( c => c.DisplayName == name );
	private void ReceiveGovernmentResult( Guid to, Guid request, byte action, byte refusal, string message ) { }
	private DrnGovernmentRefusal RunGovernmentAction( Connection caller, DrnGovernmentAction action, Connection target, string text,
		int number, int amount, Guid targetId, out string message ) { message = null; return NextAnswer; }
	public void Government( Connection caller, DrnGovernmentAction action, string text ) =>
		HandleGovernmentAction( caller, (byte)action, Guid.Empty, text, 1, 0, Guid.NewGuid() );
	partial void LogGovernmentResult( Connection caller, DrnGovernmentAction action, Connection target, string text, int number, DrnGovernmentRefusal refusal );

	partial void LogGovernment( string line );
	partial void LogBankResult( Connection caller, DrnBankAction action, DrnBankRefusal refusal );
	partial void LogBusinessResult( Connection caller, DrnBusinessAction action, DrnBusinessRefusal refusal, string business );
	partial void LogItemDrop( Connection caller, DrnItemDropRefusal code, string product, int quantity );
	partial void LogServiceResult( Connection caller, DrnServiceAction action, DrnServiceRefusal refusal, string detail );
	partial void LogStoreResult( Connection caller, DrnStoreRefusal refusal, string productId );
	partial void LogCommerceResult( Connection caller, bool purchase, bool completed, string message );
	partial void LogStaffMessage( Connection sender, string text );
	partial void LogPropertyPurchase( Connection caller, bool completed, PropertyMarketReason reason, string group );
	partial void LogPropertyRelease( Connection caller, bool completed, int refund, PropertyMarketReason reason, string group );
	partial void LogAccessChange( Connection actor, long recipient, string right, bool allow, GameObject door );
	partial void LogDoorLock( Connection caller, GameObject door, bool locked );
	partial void LogParty( Connection caller, DrnPartyAction action, long player, int value, string text, DrnPartyRefusal refusal );
	partial void LogReportBusy( Connection actor );
	partial void LogElectionPace( Connection caller );
	partial void LogBuilderPace( Connection actor );
	partial void LogBallot( Connection caller, string question, IReadOnlyList<string> labels, int choice, bool counted );
	partial void LogPetition( Connection caller, string id, bool supported );
	partial void LogCandidacy( Connection caller, bool standing );
	partial void LogBuilder( Connection actor, long account, string change );
	partial void LogJobRefused( Connection actor, string jobId, string reason );
	partial void LogReportFiled( Connection actor, long target, string reason, Guid id, string result );
	partial void LogReportAction( Connection actor, string action, Guid id );
	partial void LogStoreEdit( Connection caller, string action, string detail );
	partial void LogServicesEdit( Connection caller, string action, string detail );
	partial void LogVehiclePassEnd( Connection caller, string status );
	partial void LogMedical( Connection caller, DrnMedicalAction action, DrnMedicalRefusal refusal, string detail );

	public void PropertyBought( Connection c, string group ) => LogPropertyPurchase( c, true, PropertyMarketReason.None, group );
	public void PropertySold( Connection c, string group ) => LogPropertyRelease( c, true, 50, PropertyMarketReason.None, group );
	public void Door( Connection c, GameObject door, bool locked ) => LogDoorLock( c, door, locked );
	public void CityRecord( string line ) => LogGovernment( line );
	public void Ballot( Connection c, string question, string[] labels, int choice ) => LogBallot( c, question, labels, choice, true );
	public void ItemDrop( Connection c, string product ) => LogItemDrop( c, DrnItemDropRefusal.None, product, 2 );
	public void BankRefused( Connection c ) => LogBankResult( c, DrnBankAction.Deposit, DrnBankRefusal.TooFar );
}
