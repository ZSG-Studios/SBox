using DarkRPNext;

/// <summary>
/// Inventory capacity for the Inventory page (UI-Plan §10 "Available capacity"; project rule): the real limit the
/// server enforces on a carried inventory, never an invented one: the owner's MaxInventoryStacks and MaxInventoryUnits
/// settings (0 = unlimited, the default).
/// </summary>
public sealed partial class GameManager
{
	/// <summary>The work bound of the transfer projection; the dev session's sample limit. Not a player's capacity.</summary>
	public const int InventoryMaxStacks = 4096;

#if !SERVER
	/// <summary>Answer to <see cref="RequestInventoryCapacity(System.Guid)"/>: request, stacks used, stack limit, total units carried, unit limit (a limit of 0 is none).</summary>
	internal static event Action<Guid, int, int, int, int> InventoryCapacityReply;
#endif

	/// <summary>Ask for the local player's inventory capacity. Answered by <c>InventoryCapacityReply</c>. False when nothing was sent.</summary>
	internal static bool RequestInventoryCapacity( Guid request )
	{
		if ( request == Guid.Empty || Current is not { } manager ) return false;
		manager.InventoryCapacityRequest( request );
		return true;
	}

	[Rpc.Host]
	private void InventoryCapacityRequest( Guid request )
	{
#if SERVER
		SendInventoryCapacity( Rpc.Caller, request );
#else
		DevInventoryCapacity( Rpc.Caller, request );
#endif
	}

#if !SERVER
	partial void DevInventoryCapacity( Connection caller, Guid request );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveInventoryCapacity( Guid recipient, Guid request, int used, int limit, int units, int unitLimit )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this ) || used < 0 || limit < 0 || units < 0 || unitLimit < 0 ) return;
		InventoryCapacityReply?.Invoke( request, used, limit, units, unitLimit );
#endif
	}
}
