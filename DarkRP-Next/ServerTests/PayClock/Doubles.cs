global using Sandbox;

namespace Sandbox
{
	public static class Rpc
	{
		public sealed class HostAttribute : Attribute { }
		public sealed class BroadcastAttribute( NetFlags flags ) : Attribute { public NetFlags Flags => flags; }
		public static Connection Caller;
		public static List<Guid> SentTo = new();
		public static IDisposable FilterInclude( Connection to ) { SentTo.Add( to.Id ); return new Scope(); }
		private sealed class Scope : IDisposable { public void Dispose() { } }
	}
	public enum NetFlags { HostOnly }
	public sealed class Connection { public Guid Id = Guid.NewGuid(); public bool IsActive = true; }
	public static class RealTime { public static double NowDouble; }
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public sealed class Scene { }
	public enum Stage { FinishUpdate }
	public class GameObjectSystem( Scene scene )
	{
		public Scene Scene => scene;
		public Action Listener;
		protected void Listen( Stage stage, int order, Action run, string name ) => Listener = run;
	}
	public static class FileSystem { public static Files Data = new(); }
	public sealed class Files
	{
		public bool FileExists( string path ) => false;
		public string ReadAllText( string path ) => null;
	}
}

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal Connection Owner = new();
		internal DarkRPNext.SalarySettlement Salary;
	}
	private readonly Dictionary<Guid, Session> sessions = new();
	public static GameManager Current;
	public Scene Scene;
}

namespace DarkRPNext
{
	// The real one keeps its schedule private and passes the read through the same way.
	internal sealed class SalarySettlement
	{
		internal readonly SalarySchedule Schedule = new();
		internal bool TryReadClock( out double due, out int interval ) => Schedule.TryReadClock( out due, out interval );
	}
}
