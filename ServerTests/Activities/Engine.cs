global using Sandbox;

// Engine stand-ins: just enough of s&box for Modules/Activities' host, client API, rules and policy to compile as they
// are and run on a scripted clock. Nothing here decides anything the production code decides.
namespace Sandbox
{
	public interface IValid { bool IsValid { get; } }

	public static class ValidExtensions
	{
		public static bool IsValid( this IValid value ) => value is not null && value.IsValid;
	}

	public enum Stage { StartUpdate, FinishUpdate }

	[Flags] public enum NetFlags { None = 0, HostOnly = 1 }

	[Flags] public enum ConVarFlags { None = 0, Server = 1, Admin = 2 }

	[AttributeUsage( AttributeTargets.Method )]
	public sealed class ConCmdAttribute : Attribute
	{
		public ConCmdAttribute( string name ) { }
		public ConCmdAttribute( string name, ConVarFlags flags ) { }
		public string Help { get; set; }
	}

	public static class Rpc
	{
		public static Connection Caller { get; set; }
		public static IDisposable FilterInclude( Connection connection ) => new Scope();
		private sealed class Scope : IDisposable { public void Dispose() { } }
		[AttributeUsage( AttributeTargets.Method )] public sealed class HostAttribute : Attribute { }
		[AttributeUsage( AttributeTargets.Method )] public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags = NetFlags.None ) { } }
	}

	public static class Networking { public static bool IsHost { get; set; } = true; }
	public static class Application { public static bool IsDedicatedServer { get; set; } }
	public static class RealTime { public static double NowDouble { get; set; } = 1000; }

	public static class Log
	{
		public static readonly List<string> Lines = new();
		public static void Info( string text ) => Lines.Add( "info " + text );
		public static void Warning( string text ) => Lines.Add( "warn " + text );
	}

	public static class Game { public static Scene ActiveScene { get; set; } }

	public sealed class Scene : IValid
	{
		public bool IsValid => true;
		public bool IsDestroyed { get; set; }
		public bool IsEditor { get; set; }
		public readonly List<Player> Players = new();
		public IEnumerable<T> GetAllComponents<T>() where T : class => Players.OfType<T>();
	}

	public abstract class GameObjectSystem<T> : IDisposable where T : GameObjectSystem<T>
	{
		public static T Current { get; private set; }
		public Scene Scene { get; }
		public readonly List<Action> Listeners = new();
		protected GameObjectSystem( Scene scene ) { Scene = scene; Current = (T)this; }
		protected void Listen( Stage stage, int order, Action action, string name ) => Listeners.Add( action );
		public virtual void Dispose() { if ( ReferenceEquals( Current, this ) ) Current = null; }
	}

	public readonly record struct SteamId( ulong Value );

	public sealed class Connection
	{
		public static readonly List<Connection> All = new();
		public static Connection Local { get; set; }
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id { get; } = Guid.NewGuid();
		public SteamId SteamId { get; init; }
		public string DisplayName { get; init; } = "";
		public bool IsActive { get; set; } = true;
		public string KickedFor { get; private set; }
		public void Kick( string reason ) { KickedFor = reason; IsActive = false; }
	}

	public readonly record struct Vector3( float x, float y, float z )
	{
		public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
	}

	public struct Angles
	{
		public float pitch, yaw, roll;
		public static float NormalizeAngle( float a ) { a %= 360; return a > 180 ? a - 360 : a < -180 ? a + 360 : a; }
	}

	public sealed class GameObject { public Guid Id { get; } = Guid.NewGuid(); public bool IsDestroyed { get; set; } }
	public sealed class NetworkInfo { public Connection Owner { get; init; } }

	public sealed class PlayerController : IValid
	{
		public bool IsValid => true;
		public Angles EyeAngles { get; set; }
		public bool IsOnGround { get; set; } = true;
	}

	public sealed class Player : IValid
	{
		public bool IsValid => true;
		public GameObject GameObject { get; } = new();
		public NetworkInfo Network { get; init; }
		public float Health { get; set; } = 100;
		public Vector3 WorldPosition { get; set; }
		public PlayerController Controller { get; } = new();
		public bool IsSeated { get; set; }
		public bool IsDriving { get; set; }
		public static Player FindLocalPlayer() => Game.ActiveScene?.Players.FirstOrDefault( p => p.Network.Owner == Connection.Local );
	}

	public static class FileSystem { public static DataFiles Data { get; } = new(); }

	public sealed class DataFiles
	{
		public readonly Dictionary<string, string> Files = new( StringComparer.Ordinal );
		public bool FileExists( string path ) => Files.ContainsKey( path );
		public bool DirectoryExists( string path ) => true;
		public void CreateDirectory( string path ) { }
		public string ReadAllText( string path ) => Files[path];
		public void WriteAllText( string path, string text ) => Files[path] = text;
	}
}

namespace Sandbox.UI
{
	public static class Notices
	{
		public static readonly List<string> Shown = new();
		public static void AddNotice( string icon, Color color, string text, float seconds ) => Shown.Add( text );
	}
}

namespace Sandbox
{
	public readonly record struct Color( float r, float g, float b, float a = 1 )
	{
		public static Color White => new( 1, 1, 1 );
	}
}
