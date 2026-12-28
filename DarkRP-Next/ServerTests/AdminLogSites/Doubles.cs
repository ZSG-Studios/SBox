// What the copied methods touch, no more. Every check in them is left to the real code; these answer it.
global using Sandbox;
global using DarkRPNext;
using System.Text.Json;

/// <summary>Every hook lands here: the owner file and line it was called from, and what it was given.</summary>
static class Seen
{
	public static readonly List<(string Hook, string File, int Line, object[] Args)> Hits = new();
	public static void Hit( string hook, params object[] args )
	{
		var frame = new System.Diagnostics.StackTrace( true ).GetFrame( 2 );
		var file = System.IO.Path.GetFileName( frame?.GetFileName() ?? "" );
		var line = frame?.GetFileLineNumber() ?? 0;
		Hits.Add( (hook, file, line, args) );
		if ( Environment.GetEnvironmentVariable( "DRN_LOG_SEEN" ) is { Length: > 0 } log )
			System.IO.File.AppendAllText( log, $"{hook}|{file}|{line}\n" );
	}
}

namespace Sandbox
{
	public static class Rpc
	{
		public static Connection Caller;
		public static IDisposable FilterInclude( Connection c ) => new Scope();
		private sealed class Scope : IDisposable { public void Dispose() { } }
	}

	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Clock { public static double Now = 1000; }
	public static class RealTime { public static double NowDouble => Clock.Now; }
	public static class Time { public static double NowDouble => Clock.Now; }
	public static class Game { public static bool IsOnMenu; public static Scene ActiveScene => Scene.Current; }
	public static class Log { public static void Warning( string s ) { } public static void Info( string s ) { } public static void Error( System.Exception e ) { } }
	public static class FileSystem { public static Files Data = new(); public class Files { public bool FileExists( string p ) => false; } }

	public readonly record struct SteamId( long Value )
	{
		public static explicit operator long( SteamId id ) => id.Value;
	}

	public sealed class Connection
	{
		public static readonly List<Connection> All = new();
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id { get; } = Guid.NewGuid();
		public SteamId SteamId;
		public string DisplayName;
		public bool IsActive => All.Contains( this );
	}

	public record struct Vector3( float x, float y, float z )
	{
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3 operator *( Vector3 a, float f ) => new( a.x * f, a.y * f, a.z * f );
		public float Length => 2;
		public Vector3 Normal => this;
		public Vector3 WithZ( float v ) => this with { z = v };
		public float Distance( Vector3 other ) => 1;
	}

	public struct Rotation { public static Rotation LookAt( Vector3 v ) => default; public float Yaw() => 0; }
	public struct Transform { public Vector3 Position; public Vector3 Forward => default; public Rotation Rotation => default; }

	public struct TraceResult
	{
		public bool Hit, StartedSolid;
		public Vector3 Normal, HitPosition;
		public GameObject GameObject;
		public bool HasTag( string tag ) => false;
	}

	public sealed class SceneTrace
	{
		public GameObject Aimed;
		public SceneTrace Ray( Vector3 a, Vector3 b ) => this;
		public SceneTrace IgnoreGameObjectHierarchy( GameObject go ) => this;
		public SceneTrace IgnoreDynamic() => this;
		public SceneTrace IgnoreKeyframed() => this;
		public SceneTrace WithoutTags( params string[] tags ) => this;
		public TraceResult Run() => new() { Hit = true, Normal = new( 0, 0, 1 ), GameObject = Aimed };
	}

	public sealed class GameObjectDirectory
	{
		public readonly Dictionary<Guid, GameObject> All = new();
		public GameObject FindByGuid( Guid id ) => All.GetValueOrDefault( id );
	}

	public sealed class Scene
	{
		public static Scene Current = new();
		public bool IsDestroyed, IsEditor;
		public bool IsValid() => true;
		public SceneTrace Trace = new();
		public GameObjectDirectory Directory = new();
		public List<DarkRPNext.PropertyDoorMarker> Markers = new();
		public IEnumerable<T> GetAllComponents<T>() where T : class => Markers.OfType<T>();
	}

	public class GameObject
	{
		public Guid Id = Guid.NewGuid();
		public string Name = "object";
		public bool IsDestroyed, Active = true;
		public GameObject Root => this;
		public Scene Scene => Scene.Current;
		public object Component;
		public bool IsValid() => !IsDestroyed;
		public void Destroy() => IsDestroyed = true;
		public T GetComponent<T>( bool disabled = false ) where T : class => Component as T;
		public IEnumerable<T> GetComponentsInChildren<T>( bool disabled = false ) where T : class => Component is T t ? [t] : [];
	}

	public interface IPhysgunEvent
	{
		public class GrabEvent { public Connection Grabber; public bool Cancelled; }
		void OnPhysgunGrab( GrabEvent e );
	}

	public static class Mapping
	{
		public sealed class Door
		{
			public enum DoorState { Open, Closed }
			public bool IsProxy, IsUsable, IsLocked;
			public Door LinkedDoor;
			public DoorState State = DoorState.Closed;
		}
	}
}

// ---------------------------------------------------------------- shared city types

namespace DarkRPNext
{
	public enum DrnItemDropRefusal { None, Blocked }
	public enum DrnServiceAction : byte { Request }
	public enum DrnServiceRefusal : byte { None, Busy, NotAlive }
	public enum DrnServicePostKind { Mechanic, Office, Courier, Van }
	public enum DrnBusinessAction : byte { Hire }
	public enum DrnBusinessRefusal : byte { None, NotOwner }
	public enum DrnBankAction : byte { Deposit, Pickup }
	public enum DrnBankRefusal : byte { None, TooFar, Busy, PickupGone, RecipientFull, Unavailable }
	public enum DrnGovernmentAction : byte { Status, EnactLaw, EndEmergency }
	public enum DrnGovernmentRefusal : byte { None, Disabled, Unavailable }
	public enum DrnMedicalAction : byte { Open, Treat, Offer, Accept, Decline, Call, CancelCall, GiveUp, Calls, AcceptCall, Revive }
	public enum DrnMedicalRefusal : byte { None, Unavailable, Disabled, Busy, NoService }
	public enum DrnMedicalService : byte { Heal }
	public enum DrnPartyAction : byte { State, Invite }
	public enum DrnPartyRefusal : byte { None, Unavailable }
	public enum DrnCommsAction : byte { Send }
	public enum DrnCommsRefusal : byte { None, Unavailable, Disabled, StaffMuted, Unknown }
	public enum DrnStoreRefusal { None, NotAlive, Unavailable }
	public enum DrnStoreKind { General }
	public sealed class PropertyDoorMarker { public bool Active = true; public GameObject GameObject = new(); public Vector3 WorldPosition; public bool IsValid() => true; }

	public enum ReportStatus { Accepted, Cooldown, Disabled, AlreadyOpen, Full }
	public enum ReportOutcome { Unspecified, Upheld }
	public enum ReportChange { Claimed, Released, Resolved }
	public enum VoteStatus { Accepted, AlreadyVoted, Ineligible, UnknownChoice, Unknown }
	public enum PetitionAction { Read, Support, Withdraw }

	public static class Permissions { public const string Admin = "admin"; public static bool Has( Connection c, string p ) => true; }
	public static class PolicyValidation { public static bool Plain( string s, int min, int max ) => true; }
	public static class AddonMetadata { public static bool Plain( string s, int max ) => true; public static bool ValidId( string s ) => true; }
	public static class DrnDevSession { public static bool Active; }
	public static class DrnGovernmentText { public static string Reason( DrnGovernmentRefusal r ) => ""; }
	public static class DrnGovernmentWire { public static string Clean( string s, int max ) => s; }
	public static class DrnStoreRules { public static string Reason( DrnStoreRefusal r ) => ""; public static string KindName( object k ) => ""; }
	public static class DrnServiceText { public static string Reason( DrnServiceRefusal r ) => ""; }
	public static class DrnCommsText { public static string Clean( string s, bool b ) => s; }

	public sealed class Settings
	{
		public int ProposalSupportTarget = 3, PropShareSeconds = 60, MaxGarageGrantsPerAdmission = 5;
		public bool Enabled( string name ) => true;
	}
	public static class RpConfig { public static Settings Current = new(); public static bool EnsureLoaded() => true; }

	// ---------------- accounts
	internal abstract partial class ProfileJournal
	{
		internal sealed record Entry( int Version, long Account ) { public Guid Receipt = Guid.NewGuid(); }
		internal sealed class LinkedIntent { }
		internal sealed class AccountIndex { public List<Guid> Receipts = new(); }
		private static readonly JsonSerializerOptions Options = new();
		private readonly HashSet<long> accounts = new();
		private bool propertyRosterChecked;
		private Entry written;
		private bool AppendLinked( LinkedIntent pair ) => true;
		private void Validate( Entry e, long account, int sequence, AccountIndex index ) { }
		private string PathFor( long account, int sequence ) => "x";
		private void CreateTracked( string path, byte[] bytes ) { }
		private Entry Decode( int sequence, string json ) => written;
		private void Publish( AccountIndex index, Entry entry, string json ) { }
		private void LogLinked( LinkedIntent pair ) => Seen.Hit( "LogLinked", pair );
		private void LogRow( Entry entry ) => Seen.Hit( "LogRow", entry );
		internal sealed class Instance : ProfileJournal
		{
			public void Linked() => TryAppendLinked( new() );
			public void Row() { written = new Entry( 1, 5 ); AppendExclusive( new(), written ); }
		}
	}

	// ---------------- staff pace
	public sealed partial class DrnStaffAdmin
	{
		private const int PacePerSecond = 2;
		private readonly Dictionary<Guid, (double Window, int Count)> pace = new();
		public bool Ask( Connection c ) => Paced( c );
		private static void LogStaffPace( Connection c ) => Seen.Hit( "LogStaffPace", c );
	}

	// ---------------- messages
	public sealed partial class DrnCommsHost
	{
		internal sealed class Visitor { public long Account; public string Name; public Connection Owner; }
		internal sealed class Rules { public bool Letters = true, Events = true; }
		internal sealed class Mail
		{
			public string KnownName( long a, long b ) => "Pat";
			public DrnCommsRefusal PostLetter( long from, string name, long to, string toName, string subject, string body, bool b, Rules r, long unix, Func<int> id ) => DrnCommsRefusal.None;
			public bool PostEvent( long account, string icon, string title, string body, Rules r, long unix, Func<int> id ) => true;
		}
		public static DrnCommsHost Current = new();
		private static bool Active = true, On = true;
		private static readonly Rules rules = new();
		private static long Unix = 1;
		private bool LiveScene = true;
		internal Dictionary<Guid, Visitor> visitors = new();
		internal Mail Book = new();
		private int NewId() => 1;
		private static bool StaffMuted( Connection c ) => false;
		private Visitor VisitorOf( long account ) => visitors.Values.FirstOrDefault( v => v.Account == account );
		private static void Notice( Connection to, string icon, string text, int a, int b = 0 ) { }
		private DrnCommsRefusal Gate( Connection c, DrnCommsAction kind, out Visitor v ) { v = visitors.GetValueOrDefault( c.Id ); return DrnCommsRefusal.None; }
		private DrnCommsRefusal Apply( Visitor v, DrnCommsAction k, long player, int value, string text, string subject, string body, Guid target ) => DrnCommsRefusal.None;
		private static void ReceiveResult( Guid to, Guid request, byte action, byte refusal ) { }
		public static void Act( long player ) => HandleAction( 0, player, 0, "", "s", "hello", Guid.Empty, Guid.Empty );
		private static void LogComms( params object[] a ) => Seen.Hit( "LogComms", a );
		private static void LogLetter( params object[] a ) => Seen.Hit( "LogLetter", a );
		private static void LogEvent( string title, string body ) => Seen.Hit( "LogEvent", title, body );
	}

	// ---------------- physgun
	public sealed partial class DrnBuildLifetime
	{
		private bool Refused( Connection c ) => true;
		private void LogGrab( IPhysgunEvent.GrabEvent e ) => Seen.Hit( "LogGrab", e );
	}

	// ---------------- cars
	public sealed class FourWheelVehicle
	{
		public GameObject GameObject;
		public Scene Scene => Scene.Current;
		public GarageDriverSeat Seat;
		public bool IsValid() => true;
	}

	public class GarageDriverSeat
	{
		public GameObject GameObject;
		public Scene Scene => Scene.Current;
		public bool Active = true;
		public bool IsValid() => true;
	}

	public sealed class VehicleModel { }
	public sealed class VehicleListings
	{
		private static readonly VehicleListings one = new();
		public static VehicleListings Get( Scene s ) => one;
		public List<VehicleModel> InspectGarage( out IReadOnlyList<VehicleModel> catalog ) { var list = new List<VehicleModel>(); catalog = list; return list; }
		public bool IsCurrentInspection( IReadOnlyList<VehicleModel> c ) => true;
	}

	internal sealed partial class GarageBindings
	{
		internal sealed class Assignment
		{
			public long Account;
			public Guid RootId;
			public GameObject[] Members;
			public GuestPass Guest;
			public GarageDriverSeat DriverSeat;
			public GameObject SeatObject;
			public int ModelId;
			public string Path = "car";
		}
		internal sealed record GuestPass( Connection Owner, object OwnerSession, Connection Guest, object GuestSession, long Account, Guid Reference, (double Start, double End)? Window )
		{ public Guid ReturnReference = Guid.NewGuid(); }
		internal sealed class GrantHistory { public GrantHistory( Connection caller, object session ) { } public HashSet<Guid> Requests = new(); }
		internal sealed record GrantReview( Connection Guest, object Admission );
		internal sealed record GuestReview( Guid Token, Guid Id, FourWheelVehicle Car, object Record, Assignment Entry, GuestPass Pass, double Started );

		public const int ShortGuestMinutes = 2, TimedGuestMinutes = 10;
		public static GarageBindings Current;
		public static GarageBindings Get( Scene s ) => Current;
		public Scene Scene => Scene.Current;
		private bool bindingBusy, initialized = true;
		private readonly Dictionary<Guid, FourWheelVehicle> authored = new();
		private readonly Dictionary<FourWheelVehicle, Assignment> assigned = new();
		private readonly Dictionary<Guid, GuestReview> guestReviews = new();
		private readonly Dictionary<Guid, GrantHistory> grantHistory = new();
		public Connection Guest;
		public string Answer = "revoked";

		private object CurrentGuest( GameManager m, FourWheelVehicle c, Assignment e ) => null;
		private bool SameLivePass( GameManager m, FourWheelVehicle c, Assignment e, GuestPass p, double now ) => false;
		private bool RetireOwnerOnlyPass( FourWheelVehicle c, Assignment e ) => false;
		private bool RetireChangedDriver( FourWheelVehicle c, Assignment e ) => false;
		private bool Unclaimed( GameObject go ) => true;
		private string ApplyGuestLock( Assignment e, Connection c, object s, bool locked ) => "locked";
		private bool GuestLocked( GameManager m, Assignment e ) => false;
		private bool CurrentGrantReview( GrantReview r ) => true;
		private bool IsFreshGrantRequest( Connection c, object s, Guid request, out GrantHistory history ) { history = null; return true; }
		private bool TryGuestAccount( string account, long owner, out long target ) { target = Guest.SteamId.Value; return true; }
		private Connection UniqueGuest( long account ) => Guest;
		private bool AcceptsNewPasses( Connection g, object s, bool timed, bool shortPass ) => true;
		private bool Available( FourWheelVehicle c, Guid id ) => true;
		private bool TryDriverRestriction( GarageDriverSeat seat, out long owner, bool inspectOnly ) { owner = ownerAccount; return true; }
		private int ApprovedModel( FourWheelVehicle c, List<VehicleModel> models, out string path ) { path = "car"; return 0; }
		private long ownerAccount;

		/// <summary>One owned car in the owner's name, then the real grant.</summary>
		public string Grant( GameManager manager, Connection owner, object session, Connection guest )
		{
			Guest = guest;
			ownerAccount = owner.SteamId.Value;
			var go = new GameObject();
			var seat = new GarageDriverSeat { GameObject = go };
			var car = new FourWheelVehicle { GameObject = go, Seat = seat };
			go.Component = car;
			Scene.Directory.All[go.Id] = go;
			authored[go.Id] = car;
			assigned[car] = new() { Account = ownerAccount, RootId = go.Id, Members = [go], DriverSeat = seat, SeatObject = go };
			return EditGuestCore( manager, owner, session, go.Id, guest.SteamId.Value.ToString(), false, false, Guid.NewGuid(), true );
		}
		public string RevokeIssuedTo( GameManager m, Connection c, object s, string account ) => Answer;
		public string ConfirmGuestPasses( GameManager m, Connection c, object s, Guid token, bool issued ) => Answer;
		public string ClearGuestPasses( GameManager m, Connection c, object s, bool returnAll ) => Answer;
		public string ConfirmGrant( params object[] a ) => Answer;
		public string ConfirmLock( GameManager m, Connection c, object s, object car, bool locked, object confirmation, object saved, System.Delegate current ) => Answer;
		public string EditGuest( GameManager m, Connection c, object s, Guid key, string account, bool revoke, bool statusOnly, Guid request, bool timed = false, bool? guestLock = null,
			Func<FourWheelVehicle, bool> vehicleGuard = null, Guid? reviewToken = null, object parkingRecord = null, bool shortPass = false ) => Answer;
		public string ReturnGuestPass( GameManager m, Connection c, object s, Guid key ) => Answer;
		private static void LogVehiclePass( Connection owner, long guest, int minutes ) => Seen.Hit( "LogVehiclePass", owner, guest, minutes );
	}
}

// ---------------- a property door and its keys
namespace DarkRPNext
{
	public enum DrnDoorRefusal { Sealed, JobOnly }
	public static class DowntownHost { public static bool Active = true; }
	public static class DowntownOpenings { public const string MapId = "map"; }
	public static class DowntownDoorUse { public static bool TryUse( Connection c, object door, int expected, int revision ) => true; }
	public static class DrnJobDoors { public static bool Allows( Scene s, Connection c, GameObject go, out object why ) { why = null; return true; } }
	public static class DowntownCity { public static bool LockedDown( Scene s, Connection c ) => false; }
	public static class DrnPropertyDoors
	{
		public static bool TryGetOwner( Scene s, string map, string group, out long owner ) { owner = 1; return true; }
		public static bool IsHeld( Scene s, string map, string group ) => false;
		public static bool TryGetDoorRights( Scene s, Connection c, GameObject go, out bool canUse, out bool canLock ) { canUse = canLock = true; return true; }
	}

	internal sealed partial class DowntownDoor
	{
		public GameObject GameObject = new() { Name = "Door 4" };
		public Scene Scene => Scene.Current;
		public bool IsMoving, IsOpen, IsLocked, IsButtonGarage, sealedShut, cityDoor, IsPublicHatch;
		public int Revision = 1;
		private string groupId = "downtown.shop";
		private Connection Caller() => Rpc.Caller;
		private void ClearIfVacant() { }
		private void Move( Connection c ) { }
		public void Lock( Connection c ) { Rpc.Caller = c; HandleKeys( Revision, true ); }
		private void LogKeys( params object[] a ) => Seen.Hit( "LogKeys", a );
	}
}
