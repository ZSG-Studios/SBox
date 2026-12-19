using System.Collections.ObjectModel;

namespace DarkRPNext;

internal sealed record InventoryTransferLeg( AccountPosition Before, int HeldBefore, int Delta,
	AccountPosition After, int HeldAfter );

/// <summary>Detached calculation only. No journal format, posting authority or session publication.</summary>
internal sealed record InventoryTransfer( Guid Receipt, string ProductId, int Quantity,
	InventoryTransferLeg Debit, InventoryTransferLeg Credit )
{
	// Work bound for this projection only. Never truncate an existing inventory.
	internal const int MaxStacks = 4096;
	internal const int MaxQuantity = 8;

	internal static InventoryTransfer Plan( AccountPosition sender, int senderHeld,
		AccountPosition recipient, int recipientHeld, string productId, int quantity, Guid receipt )
	{
		if ( sender?.Valid != true || recipient?.Valid != true || sender.Account == recipient.Account
			|| sender.Sequence >= int.MaxValue - 1 || recipient.Sequence >= int.MaxValue - 1
			|| receipt == Guid.Empty || receipt == sender.Receipt || receipt == recipient.Receipt
			|| !Purchase.ValidProduct( productId ) || quantity is < 1 or > MaxQuantity
			|| senderHeld < quantity || recipientHeld < 0 || recipientHeld > int.MaxValue - quantity ) return null;

		InventoryTransferLeg Leg( AccountPosition before, int held, int delta ) =>
			new( before, held, delta, before with { Sequence = checked(before.Sequence + 1), Receipt = receipt },
				checked(held + delta) );

		return new( receipt, productId, quantity, Leg( sender, senderHeld, -quantity ), Leg( recipient, recipientHeld, quantity ) );
	}

	internal bool Valid => Debit is not null && Credit is not null
		&& this == Plan( Debit.Before, Debit.HeldBefore, Credit.Before, Credit.HeldBefore, ProductId, Quantity, Receipt );

	/// <summary>
	/// Both profiles must be independently recovered to the same ordered replay frontier.
	/// Supply all prior profile and pair receipts plus reserved property identities, and
	/// both accounts' current property exclusions. Missing evidence rejects the pair.
	/// The caller owns admission, receipt reservation and publication of both sides together.
	/// </summary>
	internal bool TryProject( Profile sender, Profile recipient, IReadOnlySet<Guid> usedOrReserved,
		IReadOnlySet<long> propertyBlocked, out Profile senderAfter, out Profile recipientAfter )
	{
		senderAfter = recipientAfter = null;
		if ( !Valid || usedOrReserved is null || propertyBlocked is null || usedOrReserved.Contains( Receipt )
			|| propertyBlocked.Contains( Debit.Before.Account ) || propertyBlocked.Contains( Credit.Before.Account ) )
			return false;

		var from = ProjectLeg( sender, Debit );
		if ( from is null ) return false;
		var to = ProjectLeg( recipient, Credit );
		if ( to is null ) return false;
		senderAfter = from;
		recipientAfter = to;
		return true;
	}

	private Profile ProjectLeg( Profile profile, InventoryTransferLeg leg )
	{
		if ( profile is null || !profile.ValidFor( leg.Before.Account )
			|| profile.Sequence != leg.Before.Sequence || profile.Receipt != leg.Before.Receipt
			|| profile.Balance != leg.Before.Balance || profile.Inventory is not { Count: <= MaxStacks } inventory )
			return null;

		var copy = new Dictionary<string, int>( StringComparer.Ordinal );
		foreach ( var item in inventory )
		{
			if ( copy.Count >= MaxStacks || item.Value <= 0 || !Purchase.ValidProduct( item.Key )
				|| !copy.TryAdd( item.Key, item.Value ) ) return null;
		}
		if ( copy.Count != inventory.Count || copy.GetValueOrDefault( ProductId ) != leg.HeldBefore ) return null;
		if ( leg.HeldAfter == 0 ) copy.Remove( ProductId );
		else
		{
			if ( leg.HeldBefore == 0 && copy.Count == MaxStacks ) return null;
			copy[ProductId] = leg.HeldAfter;
		}

		return profile with
		{
			Sequence = leg.After.Sequence,
			Receipt = Receipt,
			Inventory = new ReadOnlyDictionary<string, int>( copy )
		};
	}
}
