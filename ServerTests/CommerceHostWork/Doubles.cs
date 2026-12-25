// Stand-ins for the engine and the services around processing and rewards.
global using DarkRPNext;

public static class Application { public static bool IsDedicatedServer => true; }
public static class Networking { public static bool IsHost { get; set; } = true; }
public static class Game { public static bool IsOnMenu => false; }
public static class Time { public static double NowDouble = 100; }
public static class RealTime { public static double NowDouble = 100; }
public static class Log
{
	public static readonly List<string> Lines = new();
	public static void Warning( string text ) => Lines.Add( text );
	public static void Info( string text ) => Lines.Add( text );
	public static void Error( object error ) => Lines.Add( error?.ToString() );
}
public static class FileSystem { public static readonly NoData Data = new(); }
public sealed class NoData { public bool FileExists( string p ) => false; public string ReadAllText( string p ) => null;
	public IEnumerable<string> FindFile( string f, string p, bool r = false ) => [];
	public IEnumerable<string> FindDirectory( string f, string p = "*", bool r = false ) => [];
	public void WriteAllText( string p, string t ) { }
	public Stream OpenRead( string p ) => Stream.Null;
	public Stream OpenWrite( string p, FileMode mode = FileMode.Create ) => Stream.Null;
}

public record struct SteamId( long Value );
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId;
	public bool IsActive = true;
	public string DisplayName = "Player";
	public static Connection Find( Guid id ) => All.FirstOrDefault( x => x.Id == id );
}
public record struct Vector3( float x, float y, float z )
{
	public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
}
public sealed class Components { public object Station; public T Get<T>() where T : class => Station as T; }
public sealed class GameObject
{
	public Guid Id = Guid.NewGuid();
	public Vector3 WorldPosition;
	public Components Components = new();
	public bool Destroyed;
}
public static class Validity { public static bool IsValid( this GameObject x ) => x is { Destroyed: false }; }
public sealed class Directory_ { public readonly List<GameObject> All = new(); public GameObject FindByGuid( Guid id ) => All.FirstOrDefault( x => x.Id == id && !x.Destroyed ); }
public sealed class Scene { public Directory_ Directory = new(); }
public sealed class Player { public Vector3 WorldPosition; }

public enum NetFlags { HostOnly }
public static class Rpc
{
	public static Connection Caller;
	public static IDisposable FilterInclude( Connection c ) => new Nothing();
	private sealed class Nothing : IDisposable { public void Dispose() { } }
	public sealed class HostAttribute : Attribute { }
	public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
}

namespace DarkRPNext
{
	public sealed class DrnProcessingStation { public string Kind; }
	internal sealed class RpSettings
	{
		internal int MaxInventoryUnits, MaxInventoryStacks, MaxUnitsPerStack;
		public bool ProcessingOff;
		public bool Enabled( string module ) => true;
		public bool TryGetModule( string module, out bool on ) { on = !ProcessingOff; return true; }
	}
	internal static class RpConfig
	{
		public static readonly RpSettings Current = new();
		public static bool EnsureLoaded() => true;
	}
	public enum DrnRewardResult { Paid, OverCap, Unavailable, Refused }
}

namespace Sandbox { }
namespace DarkRPNext
{
	// Only the history view names kinds with this; nothing here reads history.
	internal static class BankRules { internal static bool Enabled( RpSettings s ) => true; internal static MoneyActivityKind BusinessKind( int kind, int cash, int bank ) => default; }
}
