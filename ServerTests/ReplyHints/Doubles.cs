namespace Sandbox
{
	public sealed class Connection
	{
		public static readonly List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public (long Value, int Unused) SteamId = (76561198000000001, 0);
		public bool IsActive = true;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	}

	public static class Rpc
	{
		public static IDisposable FilterInclude( Connection c ) => new None();
		private sealed class None : IDisposable { public void Dispose() { } }
	}
}

public sealed partial class GameManager
{
	public sealed class Route { public Guid Ticket = Guid.NewGuid(); }
	public sealed class Session { public Route Route = new(); }
	private readonly Dictionary<Guid, Session> sessions = new();
	public readonly List<string> Delivered = new();

	public Connection Join()
	{
		var c = new Connection();
		Connection.All.Add( c );
		sessions[c.Id] = new Session();
		return c;
	}

	private bool ProfileReady( Connection c ) => sessions.ContainsKey( c.Id );
	private string ReplyStatus( Connection c ) => "Citizen | $10 | ";
	private void ReceiveRoleplay( Guid recipient, Guid ticket, string message ) => Delivered.Add( message );
	private void PublishCourierGuide( Connection c ) { }

	public void Typed( Connection c, string message ) => Reply( c, message );
	public void FromScreen( Connection c, string message )
	{
		using var screen = ScreenReplies();
		Reply( c, message );
	}
	public string Broadcast( string message, bool screen )
	{
		if ( !screen ) return ScreenSafe( message );
		using var scope = ScreenReplies();
		return ScreenSafe( message );
	}
}
