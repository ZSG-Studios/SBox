using DarkRPNext;

/// <summary>
/// Dropping items into the world and picking them up (design decision 2026-12-18, "Dropping items"). Every drop and pickup
/// is a request the host validates: ownership, amount, range, life, rate, per-item and server blocks. The host replies to
/// the caller only.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Most units one drop request may take from one stack.</summary>
	public const int ItemDropMaxQuantity = 8;

#if !SERVER
	/// <summary>Result of <see cref="RequestItemDrop"/> or <see cref="RequestHeldWeaponDrop"/>: request, reason (None when
	/// dropped), product and units dropped.</summary>
	internal static event Action<Guid, DrnItemDropRefusal, string, int> ItemDropResult;

	/// <summary>Result of <see cref="RequestItemPickup"/>: drop id, reason (None when picked up), product and units received.</summary>
	internal static event Action<Guid, DrnItemDropRefusal, string, int> ItemPickupResult;
#endif

	/// <summary>Drop <paramref name="quantity"/> units of <paramref name="product"/> in front of the player. False when nothing was sent.</summary>
	public static bool RequestItemDrop( Guid request, string product, int quantity = 1 )
	{
		if ( request == Guid.Empty || product is not { Length: > 0 and <= 64 } || quantity is < 1 or > ItemDropMaxQuantity
			|| Current is not { } manager ) return false;
		manager.ItemDropRequest( request, product, quantity );
		return true;
	}

	/// <summary>Drop the weapon in the player's hands (the drop key). Only bought weapon items can be dropped; starting
	/// tools and job gear refuse with <see cref="DrnItemDropRefusal.NotDroppable"/>. False when nothing was sent.</summary>
	public static bool RequestHeldWeaponDrop( Guid request )
	{
		if ( request == Guid.Empty || Current is not { } manager ) return false;
		manager.HeldWeaponDropRequest( request );
		return true;
	}

	/// <summary>Pick up the drop with this id (Use on a <see cref="DrnItemDrop"/>). False when nothing was sent.</summary>
	public static bool RequestItemPickup( Guid dropId )
	{
		if ( dropId == Guid.Empty || Current is not { } manager ) return false;
		manager.ItemPickupRequest( dropId );
		return true;
	}

	[Rpc.Host]
	private void ItemDropRequest( Guid request, string product, int quantity )
	{
#if SERVER
		HandleItemDrop( Rpc.Caller, request, product, quantity, false );
#else
		DevItemDrop( Rpc.Caller, request, product, quantity, false );
#endif
	}

	[Rpc.Host]
	private void HeldWeaponDropRequest( Guid request )
	{
#if SERVER
		HandleItemDrop( Rpc.Caller, request, null, 1, true );
#else
		DevItemDrop( Rpc.Caller, request, null, 1, true );
#endif
	}

	[Rpc.Host]
	private void ItemPickupRequest( Guid dropId )
	{
#if SERVER
		HandleItemPickup( Rpc.Caller, dropId );
#else
		DevItemPickup( Rpc.Caller, dropId );
#endif
	}

#if !SERVER
	partial void DevItemDrop( Connection caller, Guid request, string product, int quantity, bool held );
	partial void DevItemPickup( Connection caller, Guid dropId );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveItemDropResult( Guid recipient, Guid request, int code, string product, int quantity )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this )
			|| !Enum.IsDefined( (DrnItemDropRefusal)code ) || quantity is < 0 or > ItemDropMaxQuantity ) return;
		ItemDropResult?.Invoke( request, (DrnItemDropRefusal)code, product ?? "", quantity );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveItemPickupResult( Guid recipient, Guid dropId, int code, string product, int quantity )
	{
#if !SERVER
		if ( dropId == Guid.Empty || !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this )
			|| !Enum.IsDefined( (DrnItemDropRefusal)code ) || quantity < 0 ) return;
		ItemPickupResult?.Invoke( dropId, (DrnItemDropRefusal)code, product ?? "", quantity );
#endif
	}
}

namespace DarkRPNext
{
	/// <summary>Why the host refused an item drop or pickup. Values are sent; never renumber.</summary>
	public enum DrnItemDropRefusal
	{
		None = 0,
		/// <summary>Dropping is off on this server, or inventory is off.</summary>
		Disabled = 1,
		/// <summary>Not owned, or not enough unequipped units.</summary>
		NotOwned = 2,
		/// <summary>This item can't be dropped (job gear, starting tools, a server or personal lock).</summary>
		NotDroppable = 3,
		/// <summary>Too fast; wait a moment.</summary>
		Busy = 4,
		/// <summary>Too many of your drops are already on the ground.</summary>
		TooMany = 5,
		/// <summary>No room in front of you, or you are not alive.</summary>
		NoRoom = 6,
		/// <summary>The drop is gone (taken, despawned) or out of reach.</summary>
		Gone = 7,
		/// <summary>Not done for another reason (profile not ready, storage refused).</summary>
		Unavailable = 8,
		/// <summary>Picking it up would pass the server's inventory limits.</summary>
		InventoryFull = 9,
	}
}
