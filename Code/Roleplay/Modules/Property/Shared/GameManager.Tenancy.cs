using DarkRPNext;

namespace DarkRPNext
{
	public enum DrnTenancyAction : byte { List = 0, CreateRoom = 1, DeleteRoom = 2, Offer = 3, Accept = 4, EndLease = 5, Grant = 6 }

	/// <summary>A building the caller owns, with the door keys rooms can be made from.</summary>
	public sealed record DrnTenancyBuilding( string Id, string Title, string[] Doors );

	/// <summary>A room the caller owns, rents, is offered or has rights in. Rent and interval are the lease's, else the offer's.</summary>
	public sealed record DrnTenancyRoom( string Id, string BuildingId, string Building, string Name, string[] Doors, bool Mine,
		long Tenant, string TenantName, int Rent, long IntervalSeconds, long PaidUntil, bool Overdue, bool Ending,
		bool Offered, byte Rights, DrnTenancyGuest[] Guests );

	public sealed record DrnTenancyGuest( long Player, string Name, byte Rights );

	public sealed record DrnTenancyView( DrnTenancyBuilding[] Buildings, DrnTenancyRoom[] Rooms );
}

// Room rentals: client side and wire. The host takes the actor from Rpc.Caller and checks every action itself
// (GameManager.Tenancy.Server.cs). The editor dev session has no stand-in: nothing answers there.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Request id, outcome, and everything the caller can see after it (null when unavailable).</summary>
	internal static event Action<Guid, DrnTenancyResult, DrnTenancyView> TenancyReply;
#endif

	/// <summary>
	/// One request. <paramref name="target"/> is a building id (CreateRoom) or a room id; <paramref name="text"/> is
	/// "name|door,door" for CreateRoom; <paramref name="amount"/> is the rent, or the rights for Grant.
	/// </summary>
	internal static void RequestTenancy( Guid request, DrnTenancyAction action, string target = "", long player = 0,
		int amount = 0, long intervalSeconds = 0, string text = "" )
	{
		if ( request != Guid.Empty && (target?.Length ?? 0) <= 128 && (text?.Length ?? 0) <= 1024 )
			Current?.RequestTenancyOnHost( request, (byte)action, target ?? "", player, amount, intervalSeconds, text ?? "" );
	}

	[Rpc.Host]
	private void RequestTenancyOnHost( Guid request, byte action, string target, long player, int amount, long intervalSeconds, string text )
	{
#if SERVER
		TenancyRequestOnHost( Rpc.Caller, request, action, target, player, amount, intervalSeconds, text );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTenancy( Guid recipient, Guid request, byte result, string json )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnTenancyResult ), (int)result ) ) return;
		DrnTenancyView view = null;
		try { if ( json is { Length: > 0 } ) view = System.Text.Json.JsonSerializer.Deserialize<DrnTenancyView>( json ); }
		catch ( System.Text.Json.JsonException ) { }
		TenancyReply?.Invoke( request, (DrnTenancyResult)result, view );
#endif
	}
}
