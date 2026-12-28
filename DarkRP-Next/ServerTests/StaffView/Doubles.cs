// Engine stand-ins: connections, a scene with players, a camera and a trace, input, and the staff link between the
// copied host code and the compiled client files.
using System.Text.Json;
using Sandbox;

namespace Sandbox
{
	public record struct Vector3( float x, float y, float z )
	{
		public static Vector3 Up => new( 0, 0, 1 );
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3 operator *( Vector3 a, float s ) => new( a.x * s, a.y * s, a.z * s );
	}
	public record struct Angles( float pitch, float yaw, float roll )
	{
		public Rotation ToRotation() => new( this );
	}
	// Forward follows yaw only, which is all the checks use.
	public record struct Rotation( Angles At )
	{
		public Vector3 Forward => new( MathF.Cos( At.yaw * MathF.PI / 180f ), MathF.Sin( At.yaw * MathF.PI / 180f ), 0 );
		public Angles Angles() => At;
		public static Vector3 operator *( Rotation r, Vector3 v )
		{
			var f = r.Forward;
			return new( f.x * v.x - f.y * v.y, f.y * v.x + f.x * v.y, v.z );
		}
	}

	public static class Time { public static float Delta = 0.1f; public static double Now; }
	public struct RealTimeSince
	{
		private double start;
		public static implicit operator RealTimeSince( float seconds ) => new() { start = Time.Now - seconds };
		public static implicit operator float( RealTimeSince since ) => (float)(Time.Now - since.start);
	}

	public static class Input
	{
		public static Angles AnalogLook;
		public static Vector3 AnalogMove;
		public static HashSet<string> Held = [], Cleared = [];
		public static bool Down( string action ) => Held.Contains( action );
		public static void Clear( string action ) => Cleared.Add( action );
	}

	public enum NetworkMode { Object, Never }
	[Flags] public enum GameObjectFlags { None = 0, NotSaved = 1, NotNetworked = 2 }

	public class Component
	{
		public GameObject GameObject;
		public Scene Scene => GameObject.Scene;
		public Vector3 WorldPosition { get => GameObject.WorldPosition; set => GameObject.WorldPosition = value; }
		public Rotation WorldRotation;
		public Transform Network => GameObject.Network;
		protected virtual void OnUpdate() { }
		protected virtual void OnDestroy() { }
		public void Update() => OnUpdate();
		public void Removed() => OnDestroy();
	}
	public class Transform { public DarkRPNext.Connection Owner; }

	public class GameObject
	{
		public string Name;
		public NetworkMode NetworkMode;
		public GameObjectFlags Flags;
		public Scene Scene;
		public Transform Network = new();
		public Vector3 WorldPosition;
		public bool Destroyed;
		public List<Component> All = [];
		public ComponentList Components => new( this );
		public GameObject() { }
		public GameObject( bool enabled, string name ) { Name = name; Scene = DarkRPNext.Game.ActiveScene; Scene.Objects.Add( this ); }
		public T AddComponent<T>() where T : Component, new() => Components.Create<T>();
		public void Destroy()
		{
			if ( Destroyed ) return;
			Destroyed = true;
			Scene.Objects.Remove( this );
			foreach ( var c in All ) c.Removed();
		}
	}
	public readonly struct ComponentList( GameObject owner )
	{
		public T Create<T>() where T : Component, new() { var c = new T { GameObject = owner }; owner.All.Add( c ); return c; }
		public T GetOrCreate<T>() where T : Component, new() => owner.All.OfType<T>().FirstOrDefault() ?? Create<T>();
	}
	public static class Valid
	{
		public static bool IsValid( this Component c ) => c is { GameObject.Destroyed: false };
		public static bool IsValid( this GameObject o ) => o is { Destroyed: false };
		public static bool IsValid( this Scene s ) => s is not null;
	}

	public class CameraComponent { public Vector3 WorldPosition; public Rotation WorldRotation; public HashSet<string> RenderExcludeTags = []; }
	public class AudioListener : Component { public bool Enabled; }
	public struct CameraView { public Vector3 Position; public Rotation Rotation; }
	public interface ICameraModifier
	{
		int CameraOrder { get; }
		void ModifyCamera( CameraComponent camera, ref CameraView view );
	}

	public class Scene
	{
		public List<GameObject> Objects = [];
		public CameraComponent Camera = new();
		public GameObject CreateObject() => new( true, "" );
		public IEnumerable<T> GetAllComponents<T>() => Objects.SelectMany( o => o.All ).OfType<T>();
		public IEnumerable<GameObject> GetAllObjects( bool enabled ) => Objects;
		public Tracer Trace => new();
	}
	public class Tracer
	{
		private Vector3 end;
		public Tracer Ray( Vector3 from, Vector3 to ) { end = to; return this; }
		public Tracer IgnoreGameObjectHierarchy( GameObject o ) => this;
		public Tracer Radius( float r ) => this;
		public (Vector3 EndPosition, bool Hit) Run() => (end, false);
	}

	public class ScreenPanel : Component { public int ZIndex; }
	public class StyleSheetList { public void Load( string path ) { } }
	public class Panel { public StyleSheetList StyleSheet = new(); }
	public class PanelComponent : Component
	{
		public Panel Panel = new();
		protected virtual void OnTreeFirstBuilt() { }
	}
}

namespace Sandbox.UI { public static class Unused { } }

namespace Sandbox.Diagnostics { public static class PerformanceStats { public static ulong ApproximateProcessMemoryUsage; } }

public static class Local
{
	public interface IPlayerEvents
	{
		void OnMove( ref bool allowMovement );
		void OnCameraMove( ref Sandbox.Angles angles );
	}
}
public class Player : Sandbox.Component { }

namespace DarkRPNext
{
	using Sandbox;

	public static class Game { public static Scene ActiveScene; }
	public record struct ConnectionStats( float InBytesPerSecond, float OutBytesPerSecond );
	public record struct SteamId( long Value );

	public class Connection
	{
		public static List<Connection> All = [];
		public static Connection Local;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id = Guid.NewGuid();
		public string DisplayName;
		public SteamId SteamId;
		public bool IsActive = true;
		public int Ping = 40;
		public ConnectionStats Stats = new( 2048, 4096 );
		public int Rank;
		public HashSet<string> Caps = [];
	}

	public static class Networking { public static bool IsHost = true; }
	// The staff camera only tells proximity voice where to listen from.
	public static class DrnCommsVoice { internal static Vector3? ListenFrom; }
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class DrnDevSession { public static bool Active; }
	public static class Rpc
	{
		public static Connection Only;
		public static IDisposable FilterInclude( Connection c ) { Only = c; return new Reset(); }
		private sealed class Reset : IDisposable { public void Dispose() => Only = null; }
	}

	public static class StaffAudit
	{
		public static List<string> Rows = [];
		public static void Write( Connection actor, string op, string target, string detail, bool ok ) => Rows.Add( $"{op}|{target}|{detail}|{ok}" );
		public static void Flush() { }
	}
	public static class StaffPlayers { public static void Flush() { } }

	// The staff client's side of the replies (DrnStaffAdmin's events).
	public static class DrnStaffAdmin
	{
		internal static event Action<DrnStaffView, Guid> ViewGranted;
		internal static event Action<string> DiagnosticsReceived;
		internal static event Action AccessChanged;
		internal static void Granted( DrnStaffView mode, Guid target ) => ViewGranted?.Invoke( mode, target );
		internal static void Sampled( string json ) => DiagnosticsReceived?.Invoke( string.IsNullOrEmpty( json ) ? null : json );
		internal static void Changed() => AccessChanged?.Invoke();
	}

	/// <summary>The copied host code's surroundings. Grant and Sample reach the client only when addressed to it.</summary>
	public partial class Host
	{
		private readonly Dictionary<Guid, (DrnStaffView Mode, Guid Target)> views = new();
		private readonly HashSet<Guid> diagnostics = new();
		private readonly Dictionary<Guid, (RealTimeSince Window, int Count)> pace = new();
		private readonly Dictionary<(Guid, string), RealTimeSince> refusals = new();
		private RealTimeSince sinceSample, sinceRecheck;
		private float frameTotal;
		private int frameCount;
		private static long UptimeSeconds => 3700;
		public Scene Scene => Game.ActiveScene;
		public Dictionary<Guid, int> Props = new();
		public List<(Connection Actor, string Op, string Message)> Refused = [];
		public List<(Guid To, int Mode, Guid Target)> Grants = [];
		public List<(Guid To, string Json)> Samples = [];

		private Connection FindConnection( string id ) => Guid.TryParse( id, out var g ) ? Connection.Find( g ) : null;
		private static string Name( Connection c ) => c?.DisplayName ?? "";
		private static int RankOf( Connection c ) => c.Rank;
		private static bool Has( Connection c, string capability ) => c.Caps.Contains( capability );
		private void Refuse( Connection actor, Guid request, string op, string target, string message ) => Refused.Add( (actor, op, message) );
		private void Done( Connection actor, Guid request, string op, string target, string detail, string message ) => StaffAudit.Write( actor, op, target, detail, true );
		private void Answer( Connection actor, Guid request, bool ok, string message ) { }
		private Dictionary<Guid, int> PropCounts() => Props;
		private void SyncVoiceMutes() { }
		private void Grant( Guid to, int mode, Guid target )
		{
			Grants.Add( (to, mode, target) );
			if ( to == Connection.Local?.Id && Rpc.Only?.Id == to ) DrnStaffAdmin.Granted( (DrnStaffView)mode, target );
		}
		private void Sample( Guid to, string json )
		{
			Samples.Add( (to, json) );
			if ( to == Connection.Local?.Id && Rpc.Only?.Id == to ) DrnStaffAdmin.Sampled( json );
		}

		public void SpectateNow( Connection actor, Connection target ) => Spectate( actor, Guid.NewGuid(), target?.Id.ToString() ?? "" );
		public void FreeCamNow( Connection actor ) => SetView( actor, Guid.NewGuid(), DrnStaffView.FreeCam, Guid.Empty, "Free camera on" );
		public void StopNow( Connection actor ) => StopView( actor, Guid.NewGuid() );
		public void DiagnosticsNow( Connection actor, bool on ) { if ( on ) DiagnosticsOn( actor, Guid.NewGuid() ); else DiagnosticsOff( actor, Guid.NewGuid() ); }
		public void Tick( float seconds ) { Time.Now += seconds; Time.Delta = seconds; Frame(); }
	}
}

namespace DarkRPNext.Client
{
	public partial class DrnStaffOverlay : PanelComponent
	{
		public static DrnStaffOverlay Mounted => Game.ActiveScene.GetAllComponents<DrnStaffOverlay>().SingleOrDefault();
		public void Built() => OnTreeFirstBuilt();
		public float Fps => LocalFps;
	}
	internal static class DrnStaffAdminDev { public static void Pump() { } }
	public sealed record DrnStaffReply( bool Ok, object Value ) { public T Read<T>() where T : class => Value as T; }
	internal static class DrnStaffAdminLink
	{
		public static List<(string Op, Action<DrnStaffReply> Answer)> Sent = [];
		public static Guid Send( string op, Action<DrnStaffReply> answer ) { Sent.Add( (op, answer) ); return Guid.NewGuid(); }
	}
}
