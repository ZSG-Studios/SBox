using DarkRPNext;
using System;
using System.Collections.Generic;

// Owner-only inventory browsing and equipment. The host derives the account from the caller and
// replies only to that connection. Replies are snapshots; a timeout requires a fresh read.
public sealed partial class GameManager
{
	/// <summary>Largest browse page. Larger requests are clamped.</summary>
	public const int InventoryBrowseMax = DrnInventoryWire.MaxPage;

#if !SERVER
	/// <summary>
	/// Request, inventory revision (-1 unavailable), clamped offset, total matching stacks, rows, categories
	/// present in the whole inventory, and status ("" on success). A row absent from a page is not proof that
	/// the item is gone: only a read whose filter would include it can show that.
	/// </summary>
	public static event Action<Guid, long, int, int, IReadOnlyList<DrnInventoryRow>, IReadOnlyList<string>, string> InventoryBrowseReply;

	/// <summary>
	/// Request (Guid.Empty for a host-initiated update after death, respawn, job change or inventory change),
	/// equipment revision (-1 unavailable), slots in presentation order, stored tracked units and status.
	/// </summary>
	public static event Action<Guid, long, IReadOnlyList<DrnEquipmentSlotView>, IReadOnlyList<DrnTrackedUnitView>, string> EquipmentReply;

	private Connection armorRecipient;
	private Guid armorRecipientId;
	private long armorRevision = -1;
	private string armorTier;

	/// <summary>Owner's latest equipment tier, Unarmored for a confirmed empty slot, or null if unknown.</summary>
	public static string LocalArmorTier =>
		Current is { } manager && ReferenceEquals( manager.armorRecipient, Connection.Local )
		&& manager.HasLocalRecipient( manager.armorRecipientId ) ? manager.armorTier : null;
#endif

	/// <summary>
	/// Read one range of owned stacks. Search matches ID and English label; category is a
	/// <see cref="DrnInventoryFilters"/> filter: a <see cref="DrnItemCategories"/> ID, "equipped", "favorites"
	/// (saved favourites, see RequestItemFavorite), "equippable", "slot:&lt;slot id&gt;" or empty for all.
	/// </summary>
	public static bool BrowseInventoryRange( Guid request, int offset, int count, string query, string category, DrnInventorySort sort )
	{
		if ( request == Guid.Empty || offset < 0 || count is < 1 or > InventoryBrowseMax || (query?.Length ?? 0) > 64
			|| (category?.Length ?? 0) > DrnInventoryFilters.MaxLength || Current is not { } manager ) return false;
		manager.InventoryBrowse( request, offset, count, query ?? "", category ?? "", (int)sort );
		return true;
	}

	/// <summary>Read the current equipment. Expected revision is ignored for reads.</summary>
	public static bool ReadEquipment( Guid request ) => SendEquipment( request, 0, "read", "", "", Guid.Empty );

	/// <summary>
	/// Equip one owned unit of a product into a slot. Pass a stored unit ID to pick a specific worn unit, or
	/// Guid.Empty for the best available unit. Expected must be the last confirmed equipment revision.
	/// </summary>
	public static bool RequestEquip( Guid request, long expected, string slot, string product, Guid unit ) =>
		SendEquipment( request, expected, "equip", slot, product, unit );

	/// <summary>Store the unit in a slot. Its remaining condition is kept with that unit.</summary>
	public static bool RequestUnequip( Guid request, long expected, string slot ) =>
		SendEquipment( request, expected, "unequip", slot, "", Guid.Empty );

	private static bool SendEquipment( Guid request, long expected, string operation, string slot, string product, Guid unit )
	{
		if ( request == Guid.Empty || expected < 0 || (slot?.Length ?? 0) > 24 || (product?.Length ?? 0) > 65
			|| Current is not { } manager ) return false;
		manager.EquipmentRequest( request, expected, operation, slot ?? "", product ?? "", unit );
		return true;
	}

	[Rpc.Host]
	private void InventoryBrowse( Guid request, int offset, int count, string query, string category, int sort )
	{
#if SERVER
		HandleInventoryBrowse( Rpc.Caller, request, offset, count, query, category, sort );
#else
		DevBrowse( Rpc.Caller, request, offset, count, query, category, sort );
#endif
	}

	[Rpc.Host]
	private void EquipmentRequest( Guid request, long expected, string operation, string slot, string product, Guid unit )
	{
#if SERVER
		HandleEquipment( Rpc.Caller, request, expected, operation, slot, product, unit );
#else
		DevEquipment( Rpc.Caller, request, expected, operation, slot, product );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveInventoryBrowse( Guid recipient, Guid request, long revision, int offset, int total, string rows, string categories, string status )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this ) || offset < 0 || total < 0 ) return;
		var decoded = DrnInventoryWire.DecodeRows( rows ?? "" );
		if ( decoded is null ) { decoded = Array.Empty<DrnInventoryRow>(); revision = -1; status = "Inventory reply unreadable"; }
		InventoryBrowseReply?.Invoke( request, revision, offset, total, decoded, DrnInventoryWire.DecodeCategories( categories ), status ?? "" );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveEquipment( Guid recipient, Guid request, long revision, string slots, string units, string status )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this ) ) return;
		var slotViews = DrnInventoryWire.DecodeSlots( slots ?? "" );
		var unitViews = DrnInventoryWire.DecodeUnits( units ?? "" );
		if ( slotViews is null || unitViews is null )
		{
			slotViews = Array.Empty<DrnEquipmentSlotView>();
			unitViews = Array.Empty<DrnTrackedUnitView>();
			revision = -1;
			status = "Equipment reply unreadable";
		}
		if ( !ReferenceEquals( armorRecipient, Connection.Local ) || armorRecipientId != recipient )
		{
			armorRecipient = Connection.Local;
			armorRecipientId = recipient;
			armorRevision = -1;
		}
		if ( revision < 0 ) armorTier = null;
		else if ( revision >= armorRevision )
		{
			armorRevision = revision;
			armorTier = DrnInventoryWire.ArmorTier( slotViews );
		}
		EquipmentReply?.Invoke( request, revision, slotViews, unitViews, status ?? "" );
#endif
	}
}
