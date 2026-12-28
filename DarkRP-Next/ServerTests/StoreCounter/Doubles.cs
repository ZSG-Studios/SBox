namespace DarkRPNext
{
	public enum DrnStoreKind { Gun, General }
	public enum DrnStoreRefusal { None, TooFar, Unavailable }
	public static class DrnStoreRules { public static string KindName( DrnStoreKind kind ) => kind + " Store"; }
	internal static class AddonMetadata { public static bool Plain( string s, int max ) => !string.IsNullOrWhiteSpace( s ) && s.Length <= max; }
	public static class StoreBusiness { public static string TypeId( DrnStoreKind kind ) => "store." + kind.ToString().ToLowerInvariant(); }
	internal sealed record BusinessRecord( string Id, string Name, string Type, bool Founded, long Owner, string Premises );
	internal sealed record StoreSiteSpec( string Id, DrnStoreKind Kind, string Title, Vector3 Position, float Yaw, string Group, string[] Shelves );
	internal static class StoreSites { public const int MaxSites = 4; }
}

public readonly record struct Vector3( float x, float y, float z )
{
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
	public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
	public static Vector3 operator *( Vector3 a, float s ) => new( a.x * s, a.y * s, a.z * s );
	public float Length => MathF.Sqrt( x * x + y * y + z * z );
	public Vector3 Normal => this * (1f / Length);
	public Vector3 WithZ( float value ) => new( x, y, value );
	public float Distance( Vector3 other ) => (this - other).Length;
}
public readonly record struct Rotation( float Angle )
{
	public static Rotation LookAt( Vector3 v ) => new( MathF.Atan2( v.y, v.x ) * 180f / MathF.PI );
	public float Yaw() => Angle;
}
public readonly record struct SteamId( long Value );
public sealed class Connection { public SteamId SteamId; }
public sealed class GameObject { }
public sealed class Player { public GameObject GameObject = new(); public Vector3 WorldPosition; public (Vector3 Position, Vector3 Forward, Rotation Rotation) EyeTransform; }
public sealed class PropertyDoorMarker { public GameObject GameObject = new(); public bool Active = true; public Vector3 WorldPosition; public bool IsValid() => true; }
public struct TraceResult { public bool Hit; public bool StartedSolid; public Vector3 HitPosition; public Vector3 Normal; public bool Sky; public bool HasTag( string tag ) => Sky && tag == "sky"; }
public sealed class SceneDouble
{
	public TraceResult Looking;
	public TraceResult Above = new() { Hit = true };
	public string[] RoofSkips = [];
	public Func<Vector3, Vector3, TraceResult> Sight = ( from, to ) => default;
	public readonly List<PropertyDoorMarker> Doors = new();
	public TraceDouble Trace => new() { Scene = this };
	public IEnumerable<T> GetAllComponents<T>() => Doors.Cast<T>();
}
public struct TraceDouble
{
	public SceneDouble Scene;
	private Vector3 from, to;
	public TraceDouble Ray( Vector3 start, Vector3 end ) => this with { from = start, to = end };
	public TraceDouble IgnoreGameObjectHierarchy( GameObject o ) => this;
	private string[] skipped;
	public TraceDouble IgnoreDynamic() => this;
	public TraceDouble IgnoreKeyframed() => this;
	public TraceDouble WithoutTags( params string[] tags ) => this with { skipped = tags };
	// The eye ray starts at the stand-in eye (the origin), the roof ray goes straight up, anything else is the door sight line.
	public TraceResult Run() => from == default ? Scene.Looking
		: from.x == to.x && from.y == to.y ? Roof()
		: Scene.Sight( from, to );
	private TraceResult Roof() { Scene.RoofSkips = skipped ?? []; return Scene.Above; }
}
public static class Log { public static void Info( string s ) { } public static void Warning( string s ) { } }

public sealed partial class GameManager
{
	public readonly SceneDouble Scene = new();
	public readonly Player Pawn = new();
	internal string storeMap = "map";
	internal (List<DarkRPNext.StoreSiteSpec> Sites, int X) storeConfig = (new(), 0);
	internal List<DarkRPNext.BusinessRecord> records = new();
	// Moving a detached business in is BusinessBook's own test (Business/RoundTwoChecks).
	private sealed class Book( IEnumerable<DarkRPNext.BusinessRecord> all )
	{
		public IEnumerable<DarkRPNext.BusinessRecord> All => all;
		public bool MoveIn( string id, long owner, string premises ) => false;
		public DarkRPNext.BusinessRecord Get( string id ) => all.FirstOrDefault( r => r.Id == id );
	}
	private Book businessBook => new( records );
	public readonly Dictionary<GameObject, (long Owner, string Premises)> Owned = new();
	public readonly List<string> Said = new();
	public int Saves;
	public readonly List<string> Logged = new();
	private void LogStoreEdit( Connection c, string action, string detail ) => Logged.Add( action + " " + detail );

	private DarkRPNext.DrnStoreRefusal StoreActor( Connection c, out Player pawn, out int a, out int b ) { pawn = Pawn; a = b = 0; return DarkRPNext.DrnStoreRefusal.None; }
	private bool EnsureBusinesses() => true;
	private void StoreSayReason( Connection c, DarkRPNext.DrnStoreRefusal refusal ) => Said.Add( refusal.ToString() );
	private void StoreSay( Connection c, string key, params object[] values ) => Said.Add( key );
	private bool TryOwnedBusinessPremises( GameObject door, long account, out string premises )
	{
		premises = null;
		if ( !Owned.TryGetValue( door, out var entry ) || entry.Owner != account ) return false;
		premises = entry.Premises;
		return true;
	}
	private bool TrySaveStoreSites( DarkRPNext.StoreSiteSpec[] sites, out string error )
	{
		error = "";
		Saves++;
		storeConfig = (sites.ToList(), 0);
		return true;
	}
	public void Place( Connection c ) => StoreCounterOnHost( c );
}
