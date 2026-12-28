// Engine and other-module stand-ins for the compiled staff files. None of them is under test.
global using DarkRPNext;

namespace Sandbox
{
	namespace Diagnostics
	{
		public static class PerformanceStats { public static long ApproximateProcessMemoryUsage = 512L * 1024 * 1024; }
	}
}

namespace DarkRPNext.Api
{
	public sealed record AddonRow( string Id, string Kind, bool Enabled, string Name, string Detail );
	public static class Rp
	{
		public static class Addons { public static IEnumerable<AddonRow> GetAll() => Array.Empty<AddonRow>(); }
	}
}

namespace DarkRPNext
{
	public struct Color { public static Color Orange, Green; }
	public static class FileSystem { public static MemoryData Data { get; set; } = new(); }
	public sealed class MemoryData : DrnStandins.TextFiles
	{
		public bool FailWrite;
		public override string ReadAllText( string path ) => Files[path];
		public override void WriteAllText( string path, string text )
		{
			if ( FailWrite ) throw new IOException( "write failed" );
			Files[path] = text;
		}
	}
	public static class Log
	{
		public static readonly List<string> Lines = new();
		public static void Info( string text ) => Lines.Add( text );
		public static void Warning( string text ) => Lines.Add( "Warning " + text );
	}
	public readonly record struct SteamId( long Value );
	public sealed class ConnectionStats { public float InBytesPerSecond, OutBytesPerSecond; }
	public sealed class Connection( long account, string name )
	{
		public static List<Connection> All = new();
		public static Connection Local;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id { get; } = Guid.NewGuid();
		public SteamId SteamId { get; } = new( account );
		public string DisplayName { get; } = name;
		public bool IsActive = true;
		public float Ping = 20;
		public ConnectionStats Stats = new();
	}
	public struct RealTimeSince
	{
		public static double Clock = 1000;
		private double start;
		public static implicit operator RealTimeSince( float seconds ) => new() { start = Clock - seconds };
		public static implicit operator float( RealTimeSince since ) => (float)(Clock - since.start);
	}
	public static class Time { public static float Delta = 0.02f; }
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class LaunchArguments { public static string Map; }
	public static class Game
	{
		public static Scene ActiveScene;
		public static List<string> Loaded = new();
		public static bool SceneLoads = true;
		public static bool ChangeScene( string scene ) { Loaded.Add( scene ); return SceneLoads; }
	}
	public static class Rpc
	{
		public static IDisposable FilterInclude( Connection c ) => new Scope();
		private sealed class Scope : IDisposable { public void Dispose() { } }
	}
	public sealed class Ownable { public Connection Owner; }
	public sealed class MapInstance
	{
		public bool UseMapFromLaunch = true;
		public string MapName = "thieves.rpdowntown3t";
		public bool IsValid() => true;
	}
	public sealed class Scene
	{
		public List<object> Components = new();
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
		public IEnumerable<object> GetAllObjects( bool enabled ) => Components;
	}
	public sealed class CleanupSystem
	{
		public static CleanupSystem Current;
		public static Action<Connection> PlayerCleanup;
		public bool HasBaseline = true;
		public void Cleanup() { }
		public static void CleanupPlayer( Connection c ) => PlayerCleanup?.Invoke( c );
	}
	public static class Component
	{
		public interface INetworkListener
		{
			bool AcceptConnection( Connection connection, ref string reason );
			void OnActive( Connection connection );
		}
	}
	public enum Stage { StartUpdate }
	public abstract class GameObjectSystem<T>
	{
		public Scene Scene;
		protected void Listen( Stage stage, int order, Action action, string name ) { }
		public virtual void Dispose() { }
	}
	internal static class ModerationRoles
	{
		internal static long ReadIndividualAccount( string text ) =>
			text is { Length: 17 } && long.TryParse( text, out var id ) && id > 76561197960265728 ? id : throw new System.Text.Json.JsonException();
	}
	// Group membership and capabilities come from the real StaffGroups; the role file grants nothing here.
	internal sealed class StaffAccess
	{
		internal static StaffAccess Current = new();
		internal static StaffAccess Get( Scene scene ) => Current;
		internal Scene Scene;
		internal StaffGroups Groups { get; } = new();
		internal bool Has( Connection actor, string capability ) => actor is not null && Groups.Has( actor.SteamId.Value, capability );
		internal bool HasAccount( long account, string capability ) => Groups.Has( account, capability );
		internal int Rank( Connection actor ) => actor is null ? 0 : Groups.RankOf( actor.SteamId.Value );
		internal string[] Capabilities( Connection actor ) => DrnStaffCapability.All.Where( c => Has( actor, c ) ).ToArray();
	}
	internal sealed record LiveSetting( string Key, string Label, bool IsModule, int Value, int Min, int Max );
	internal static class RpConfig
	{
		internal static int Salary = 100;
		internal static string Preview = "salary 100 → 120", ReloadError;
		internal static int Reloads;
		internal static string NormalizeMapId( string id ) => id is not null && System.Text.RegularExpressions.Regex.IsMatch( id, "^[a-z0-9_]+\\.[a-z0-9_]+$" ) ? id : "";
		internal static IEnumerable<LiveSetting> LiveSettings() => new[] { new LiveSetting( "salary", "Salary", false, Salary, 0, 500 ) };
		internal static bool TryApplyLive( string key, int value, out string error )
		{
			error = value is < 0 or > 500 ? "Out of range." : null;
			if ( error is null ) Salary = value;
			return error is null;
		}
		internal static string PreviewText() => Preview;
		internal static string StatusText() => "Settings loaded";
		internal static Dictionary<string, bool> ModuleList() => new() { ["Custody"] = true, ["Parties"] = false };
		internal static bool TryReloadForStaff( out string error )
		{
			error = ReloadError;
			if ( error is null ) Reloads++;
			return error is null;
		}
	}
}

public sealed class GameManager
{
	public static GameManager Current = new();
	public readonly List<(DarkRPNext.Connection Who, string Reason)> Kicked = new();
	public bool TakeReadBudget( DarkRPNext.Connection c ) => true;
	public void Kick( DarkRPNext.Connection c, string reason ) => Kicked.Add( (c, reason) );
	public void PruneReportClaims( bool staffReloaded ) { }
	internal Action CaptureStaffChoiceInvalidation( StaffAccess access, Func<long, bool> allowed ) => null;
}

namespace DarkRPNext
{
	public sealed partial class DrnStaffAdmin : GameObjectSystem<DrnStaffAdmin>
	{
		internal readonly List<(Guid To, bool Ok, string Message, string Json)> Replies = new();
		internal readonly List<(Guid To, string Json)> Samples = new();
		internal string Muted = "";
		partial void Start();
		partial void Handle( Connection caller, Guid request, string op, string first, string second, int value );
		internal static DrnStaffAdmin Get( Scene scene ) => null;
		private void Reply( Guid to, Guid request, bool ok, string message, string json ) => Replies.Add( (to, ok, message, json) );
		private void Changed( Guid to ) { }
		private void Grant( Guid to, int mode, Guid target ) { }
		private void Sample( Guid to, string json ) => Samples.Add( (to, json) );
		private void VoiceMutes( string ids ) => Muted = ids;
		private void VoiceListeners( string ids ) { }

		internal (Guid To, bool Ok, string Message, string Json) Send( Connection from, string op, string first = "", string second = "", int value = 0 )
		{
			RealTimeSince.Clock += 1.5;
			var before = Replies.Count;
			Handle( from, Guid.NewGuid(), op, first, second, value );
			return Replies.Count > before ? Replies[^1] : default;
		}
		internal void Tick() { RealTimeSince.Clock += 1.5; Frame(); }
		internal bool Accepts( Connection c, out string reason )
		{
			reason = "";
			return ((Component.INetworkListener)this).AcceptConnection( c, ref reason );
		}
		internal void Active( Connection c ) => ((Component.INetworkListener)this).OnActive( c );
	}
}
