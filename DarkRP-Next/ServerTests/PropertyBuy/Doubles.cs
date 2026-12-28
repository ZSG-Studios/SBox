global using Sandbox;
global using Scene = SceneDouble;
using DarkRPNext;

namespace Sandbox
{
	public static class FileSystem { public static Mem Data { get; } = new(); public class Mem { public bool FileExists( string p ) => false; public string ReadAllText( string p ) => ""; public IEnumerable<string> FindFile( string a, string b, bool c ) => []; public IEnumerable<string> FindDirectory( string a, string b, bool c ) => []; public Stream OpenRead( string p ) => throw new IOException(); public Stream OpenWrite( string p, FileMode m ) => throw new IOException(); public void CreateDirectory( string p ) { } public void WriteAllText( string p, string t ) => throw new IOException(); public bool DirectoryExists( string p ) => false; } }
}

public static class Log { public static void Info( string s ) { } public static void Error( string s ) => Console.WriteLine( "error: " + s ); public static void Warning( string s ) => Console.WriteLine( "warning: " + s ); }
public static class RealTime { public static double NowDouble = 100; }
public static class Time { public static double NowDouble = 100; }
public static class Application { public static bool IsDedicatedServer = true; }
public static class Networking { public static bool IsHost = true; }
public static class Game { public static bool IsOnMenu; public static SceneDouble ActiveScene; }
public readonly record struct SteamId( long Value ) { public static implicit operator long( SteamId id ) => id.Value; }
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	public Guid Id = Guid.NewGuid(); public SteamId SteamId; public string DisplayName = ""; public bool IsActive = true;
}
public readonly record struct Vector3( float X )
{
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.X + b.X );
	public static Vector3 operator *( Vector3 a, float s ) => new( a.X * s );
	public float Distance( Vector3 other ) => Math.Abs( X - other.X );
}
public sealed class GameObject
{
	public SceneDouble Scene; public bool IsDestroyed;
}
public static class ValidExtensions
{
	public static bool IsValid( this GameObject o ) => o is not null;
	public static bool IsValid( this Player p ) => p is not null;
	public static bool IsValid( this ControllerDouble c ) => c is not null;
	public static bool IsValid( this SceneDouble s ) => s is not null;
}
public sealed class ControllerDouble { }
public sealed class Player
{
	public GameObject GameObject = new(); public float Health = 100; public ControllerDouble Controller = new(); public object PlayerData = new();
	public Vector3 WorldPosition; public (Vector3 Position, Vector3 Forward) EyeTransform = (new Vector3( 0 ), new Vector3( 1 ));
}
public struct TraceResult { public bool Hit; public bool StartedSolid; public GameObject GameObject; public Vector3 HitPosition; }
public sealed class SceneDouble
{
	public bool IsDestroyed, IsEditor;
	/// <summary>The door the player looks at.</summary>
	public GameObject LookedAt;
	public TraceDouble Trace => new() { Scene = this };
}
public struct TraceDouble
{
	public SceneDouble Scene;
	public TraceDouble Ray( Vector3 from, Vector3 to ) => this;
	public TraceDouble IgnoreGameObjectHierarchy( GameObject o ) => this;
	public TraceResult Run() => new() { Hit = Scene.LookedAt is not null, GameObject = Scene.LookedAt, HitPosition = new( 50 ) };
}

namespace DarkRPNext
{ internal enum BankPostResult { Unavailable, Refused, Applied, Repeated } }

namespace DarkRPNext
{
	internal sealed class PropertyDoorGroup( string mapId, string groupId ) { public string MapId = mapId; public string GroupId = groupId; }
	internal sealed record PropertyDoorBinding( PropertyDoorGroup Group, string DoorKey );
	internal sealed class PropertyBindings
	{
		public static readonly PropertyBindings Value = new();
		public readonly Dictionary<GameObject, (PropertyDoorBinding Door, int? Price)> Doors = new();
		public object PurchaseGeneration = new();
		public static PropertyBindings Get( SceneDouble scene ) => Value;
		public bool IsBound( PropertyKey key ) => Doors.Values.Any( d => d.Door.Group.MapId == key.MapId && d.Door.Group.GroupId == key.GroupId );
		public bool TryResolve( GameObject target, out PropertyDoorBinding door, out int? price )
		{
			var found = Doors.TryGetValue( target, out var entry );
			(door, price) = entry;
			return found;
		}
	}
	internal sealed partial class PropertyTitleLookup( SceneDouble scene, PropertyJournal journal )
	{
		public static PropertyTitleLookup Current;
		public SceneDouble Scene = scene;
		private readonly PropertyJournal journal = journal;
		private bool Available => true;
		public PropertyJournal RecoveryJournal => journal;
		public static PropertyTitleLookup Get( SceneDouble s ) => Current;
	}
	public sealed class RpSettings { public int MaxProperties = 3; public bool Enabled( string name ) => true; }
	internal static class RpConfig
	{
		public static RpSettings Current = new();
		public static string NormalizeMapId( string map ) => map?.Trim().ToLowerInvariant();
		public static bool EnsureLoaded() => true;
		public static RpSettings ValidatedSettingsForMap( string map ) => Current;
	}
	internal static class NamespacedId { public static bool IsValid( string id ) => true; }
	internal static partial class Businesses
	{
		private static GameManager Host => GameManager.Current;
		public static bool Available = true;
		private static void RaiseDuty( string id, long account, bool on ) { }

		internal static BusinessTypeTemplate TypeOf( BusinessRecord business ) => null;
	}
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public readonly SceneDouble Scene = new();
	public static long BusinessNow => 2000;
	private readonly Dictionary<string, long> premisesAttempts = new( StringComparer.Ordinal );
	internal BusinessBook LoadedBusinessBook { get; set; }
	internal BusinessPolicy BusinessSettings { get; set; }

	private sealed partial class Session { public double NextRequest; }
	private readonly Dictionary<Guid, Session> sessions = new();
	internal Profiles profiles;
	private IProfileSession Accounts => profiles;
	private PropertyJournal titleJournal;
	private bool startingProperty;
	private bool marketRepaired;
	private readonly Player pawn = new();

	public bool ProfileReady( Connection c ) => c is not null && sessions.ContainsKey( c.Id ) && Accounts.Get( c.Id ) is not null;
	private Player FindLivePlayer( Connection c ) => pawn;
	private bool IsCurrentPlayerData( object data, Connection c ) => true;
	private bool PropertyMarketCaller( Connection caller, Guid id, out Session session ) => sessions.TryGetValue( caller.Id, out session ) && id != Guid.Empty;
	private PropertyJournal OpenPropertyMarket() => titleJournal;
	private static bool CityDepartmentPremises( string group ) => false;
	private bool AimedPropertyDoor( Connection caller, out GameObject target, out int? price, out string title )
	{
		title = "";
		return TryAimAtProperty( caller, out target, out _, out price );
	}
	private bool TryAimAtProperty( Connection caller, out GameObject target, out PropertyDoorBinding door, out int? price )
	{
		target = Scene.LookedAt; door = null; price = null;
		return target is not null && PropertyBindings.Value.TryResolve( target, out door, out price );
	}
	partial void LogPropertyPurchase( Connection caller, bool completed, PropertyMarketReason reason, string group );

	public Guid QuoteCode; public int QuotePrice; public PropertyMarketReason QuoteReason = (PropertyMarketReason)(-1);
	public bool Bought; public PropertyMarketReason BuyReason;
	private void ReceivePropertyQuote( Guid to, Guid token, Guid code, int price, string title, int reason ) { QuoteCode = code; QuotePrice = price; QuoteReason = (PropertyMarketReason)reason; }
	private void ReceivePropertyPurchase( Guid to, Guid code, bool completed, int reason ) { Bought = completed; BuyReason = (PropertyMarketReason)reason; }

	internal void Attach( PropertyJournal journal, Profiles players ) { titleJournal = journal; profiles = players; }
	public void Join( Connection c ) => sessions[c.Id] = new Session();
	public void Ask( Connection c ) => SendPropertyQuote( c, Guid.NewGuid() );
	public void Confirm( Connection c, Guid code ) => CompletePropertyPurchase( c, code );
	internal void Sync( PropertyTitleLookup lookup, IReadOnlyList<(PropertyKey Key, GameObject Target, int? Price)> groups ) => SyncBusinessPremises( lookup, groups );
}

public static class Rpc { public static IDisposable FilterInclude( Connection c ) => new Nothing(); private sealed class Nothing : IDisposable { public void Dispose() { } } }
