// Engine and surrounding-service stand-ins. Nothing here is under test.
global using Sandbox;
global using DarkRPNext;
global using Vector3 = Sandbox.Vector3;

namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z )
	{
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator *( Vector3 v, float s ) => new( v.x * s, v.y * s, v.z * s );
		public float LengthSquared => x * x + y * y + z * z;
		public float Distance( Vector3 o ) => MathF.Sqrt( (this - o).LengthSquared );
	}
	public abstract class GameResource { }
	public enum AssetTypeFlags { NoEmbedding }
	public sealed class AssetTypeAttribute : Attribute
	{
		public string Name { get; set; }
		public string Extension { get; set; }
		public AssetTypeFlags Flags { get; set; }
	}
	public static class ResourceLibrary
	{
		public static IEnumerable<T> GetAll<T>() where T : GameResource => Array.Empty<T>();
	}
	public struct RealTimeUntil
	{
		private double end;
		public static implicit operator RealTimeUntil( float seconds ) => new() { end = RealTime.NowDouble + seconds };
		public static implicit operator bool( RealTimeUntil until ) => RealTime.NowDouble >= until.end;
	}

	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Game { public static bool IsOnMenu; public static Scene ActiveScene; }
	public static class Time { public static double NowDouble = 100; }
	public static class RealTime { public static double NowDouble = 100; }
	public static class Log
	{
		public static readonly List<string> Warnings = new(), Infos = new(), Errors = new();
		public static void Warning( string m ) => Warnings.Add( m );
		public static void Info( string m ) => Infos.Add( m );
		public static void Error( string m ) => Errors.Add( m );
		public static void Error( Exception e ) => Errors.Add( e.Message );
	}
	[Flags] public enum ConVarFlags { Server = 1, Admin = 2 }
	[AttributeUsage( AttributeTargets.All )] public sealed class ConCmdAttribute( string name = "" ) : Attribute
	{
		public string Name => name;
		public string Help { get; set; }
		public ConVarFlags Flags { get; set; }
		public ConCmdAttribute( string name, ConVarFlags flags ) : this( name ) => Flags = flags;
	}
	public enum NetFlags { HostOnly }
	public static class Networking { public static bool IsHost = true; }
	public static class Rpc
	{
		public sealed class HostAttribute : Attribute { }
		public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
		public static Connection Caller;
		public static IDisposable FilterInclude( Connection c ) => new Scope();
		private sealed class Scope : IDisposable { public void Dispose() { } }
	}
	public record struct SteamId( long Value ) { public static implicit operator long( SteamId id ) => id.Value; }
	public sealed class Connection( long account )
	{
		public static readonly List<Connection> All = new();
		public static Connection Local;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id { get; } = Guid.NewGuid();
		public SteamId SteamId => new( account );
		public bool IsActive = true;
		public bool IsHost;
	}
	public static class Permissions
	{
		public const string Admin = "admin";
		public static bool Has( Connection c, string permission ) => false;
	}

	/// <summary>In-memory FileSystem.Data: create-new writes commit when the stream closes. FailUnder breaks writes below a folder.</summary>
	public sealed class Disk : DrnStandins.ByteFiles
	{
		public string FailUnder;
		public override string ReadAllText( string p ) => System.Text.Encoding.UTF8.GetString( Files[p] );
		// Nothing is in the file until the stream is disposed, and a folder can be made to fail.
		public override Stream OpenWrite( string p, FileMode mode = FileMode.Create )
		{
			if ( FailUnder is not null && p.StartsWith( FailUnder ) ) throw new IOException( "disk failed " + p );
			if ( mode == FileMode.CreateNew && Files.ContainsKey( p ) ) throw new IOException( "exists " + p );
			return new Pending( Files, p );
		}
		private sealed class Pending( Dictionary<string, byte[]> files, string path ) : MemoryStream
		{
			protected override void Dispose( bool disposing ) { files[path] = ToArray(); base.Dispose( disposing ); }
		}
	}
	public static class FileSystem { public static Disk Data = new(); }

	public enum Stage { StartUpdate }
	public interface ISceneStartup { void OnHostInitialize() { } }
	public abstract class GameObjectSystem { public virtual void Dispose() { } }
	public class GameObjectSystem<T> : GameObjectSystem where T : GameObjectSystem<T>
	{
		public GameObjectSystem( Scene scene ) { Scene = scene; }
		public Scene Scene { get; }
		public static T Get( Scene scene ) => scene?.Systems.OfType<T>().FirstOrDefault();
	}
	public class Scene
	{
		public bool IsDestroyed, IsEditor;
		public readonly List<object> Systems = new();
		public bool IsValid() => true;
		public SceneTrace Trace = new();
	}
	public struct TraceResult { public bool Hit, StartedSolid; public GameObject GameObject; public Vector3 HitPosition; }
	public class SceneTrace
	{
		private GameObject ignored;
		private Vector3 from;
		public SceneTrace Ray( Vector3 a, Vector3 b ) { from = a; return this; }
		public SceneTrace IgnoreGameObjectHierarchy( GameObject g ) { ignored = g; return this; }
		public TraceResult Run() => ignored?.Aimed is { } door
			? new() { Hit = true, GameObject = door, HitPosition = from + new Vector3( 40, 0, 0 ) } : default;
	}
	public class GameObject
	{
		public Scene Scene;
		public bool Active = true, IsDestroyed;
		public GameObject Aimed;
	}
	public static class Validity
	{
		public static bool IsValid( this GameObject g ) => g is { IsDestroyed: false };
		public static bool IsValid( this Player p ) => p is not null;
		public static bool IsValid( this PlayerController c ) => c is not null;
		public static bool IsValid( this Scene s ) => s is not null;
	}
	public class PlayerData { }
	public class PlayerController { }
	public record struct Eye( Vector3 Position, Vector3 Forward );
	public class Player
	{
		public GameObject GameObject;
		public PlayerController Controller = new();
		public PlayerData PlayerData = new();
		public float Health = 100;
		public Vector3 WorldPosition;
		public Eye EyeTransform => new( WorldPosition + new Vector3( 0, 0, 64 ), new Vector3( 1, 0, 0 ) );
	}
}

namespace DarkRPNext
{
	public sealed record PropertyGroupDefinition( string GroupId, string MapId, string Title, IReadOnlyList<string> DoorKeys );
	public readonly record struct PropertyDoorBinding( string DoorKey, PropertyGroupDefinition Group );

	/// <summary>Stand-in for the map's marker bindings: a table of door objects, groups and prices.</summary>
	internal sealed class PropertyBindings : GameObjectSystem<PropertyBindings>
	{
		internal readonly Dictionary<GameObject, (PropertyDoorBinding Door, int? Price)> Doors = new();
		internal object PurchaseGeneration = new();
		public PropertyBindings( Scene scene ) : base( scene ) { }
		internal static string PriceText( int? price, bool french ) => $"{price}";
		internal bool TryResolve( GameObject target, out PropertyDoorBinding door, out int? price ) =>
			TryResolve( target, out door, out price, null, out _ );
		internal bool TryResolve( GameObject target, out PropertyDoorBinding door, out int? price, bool? french, out string title )
		{
			(door, price, title) = (default, null, null);
			if ( target is null || !Doors.TryGetValue( target, out var row ) ) return false;
			(door, price, title) = (row.Door, row.Price, row.Door.Group.Title);
			return true;
		}
		internal bool IsBound( PropertyKey key ) => Doors.Values.Any( d => d.Door.Group.GroupId == key.GroupId );
	}
	internal static class RpConfig
	{
		internal static RpSettings Current = RpSettings.Parse( "{}" );
		internal static bool EnsureLoaded() => Current is not null;
		internal static RpSettings ValidatedSettingsForMap( string map ) => Current;
		internal static string NormalizeMapId( string map ) => map?.Trim().ToLowerInvariant() ?? "";
	}
	internal enum DrnBusinessGroup { Store, Government }
	internal sealed record BusinessTypeRow( DrnBusinessGroup Group );
	internal static class Businesses
	{
		internal static readonly HashSet<string> Department = new();
		internal static string ForPremises( string group ) => Department.Contains( group ) ? group : null;
		internal static BusinessTypeRow TypeOf( string business ) => new( DrnBusinessGroup.Government );
		internal static bool HasPremisesAccess( Connection c, string group ) => false;
	}
	internal static partial class DrnPropertyDoors { }
}

// What the compiled GameManager files use from the rest of GameManager.
public sealed partial class GameManager
{
	private sealed partial class Session { internal double NextRequest; }
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Profiles profiles;
	private IProfileSession Accounts => profiles;
	internal static GameManager Current;
	internal readonly Scene Scene;
	private bool startingProperty;
	private readonly Dictionary<Connection, Player> pawns = new();

	// Party host members DrnParties reads.
	internal PartyPolicy PartySettings = PartyPolicy.Parse( "{}" );
	internal PartyBook LoadedPartyBook;

	private bool ProfileReady( Connection c ) => c is not null && sessions.ContainsKey( c.Id ) && profiles.Get( c.Id )?.Account == c.SteamId.Value;
	private Player FindLivePlayer( Connection c ) => c is not null && pawns.GetValueOrDefault( c ) is { Health: > 0 } p ? p : null;
	private bool IsCurrentPlayerData( PlayerData data, Connection c ) => data is not null;
	private bool OwnsActiveScene() => Game.ActiveScene == Scene;
	private void Reply( Connection c, string text ) { }
}

// Room rentals (ServerTests/Tenancy covers the rules): nothing is let here, and no unit is retired.
public sealed partial class GameManager
{
	internal void RoomDoorRights( Sandbox.Connection caller, string building, string door, ref bool canUse, ref bool canLock ) { }
	private bool BuildingLet( string building ) => false;
}

namespace DarkRPNext
{
	internal static class DowntownOpenings { internal const string MapId = "facepunch.downtown"; }
	internal static class DowntownBuildings
	{
		internal sealed record RetiredUnit( string Id, string Building, int Price );
		internal static IReadOnlyList<RetiredUnit> Retired => System.Array.Empty<RetiredUnit>();
	}
}
