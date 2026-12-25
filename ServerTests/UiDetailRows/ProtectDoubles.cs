// Stand-ins for what GameManager.DevSession.Protect.cs (compiled as it is) touches.
public sealed class Connection
{
	public static Connection Local { get; } = new();
	public Guid Id { get; } = Guid.NewGuid();
}

public static class Rpc
{
	public static IDisposable FilterInclude( Connection target ) => new Scope();
	private sealed class Scope : IDisposable { public void Dispose() { } }
}

namespace DarkRPNext
{
	public static class AddonMetadata { public static bool ValidId( string id ) => id is { Length: >= 3 and <= 65 } && id.Contains( '.' ); }
}

public sealed partial class GameManager
{
	public sealed class DevProfile
	{
		public readonly Dictionary<string, int> Inventory = new();
		public readonly HashSet<string> ProtectedItems = new();
		public long InventoryRevision = 1;
	}

	public DevProfile Dev = new();
	public readonly List<(Guid Request, string Id, int Held, bool Personal, bool Locked)> Replies = new();
	private DevProfile DevSessionFor( Connection caller ) => Dev;
	private void ReceiveReviewedProtectionResult( Guid recipient, Guid request, string id, int held, bool personal, bool locked ) =>
		Replies.Add( (request, id, held, personal, locked) );
	public void Ask( Guid request, string id, int count, bool personal, bool enabled ) =>
		DevProtectStack( Connection.Local, request, id, count, personal, enabled );
}
