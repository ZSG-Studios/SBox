using System.Security.Cryptography;
using System.Text.Json;

namespace DarkRPNext;

// Version 8 credits units of one item to one account (an item picked up from the world, or a dropped item returned when its
// pickup despawned). No money moves. Like version 4 (the single-unit item debit), the row carries a digest of the position,
// product, prior holding, quantity, receipt and reference it was built from; replay rebuilds it and rejects any difference.
// Reference names the world pickup the units came from. Create-only and append-only like every other row.
internal abstract partial class ProfileJournal : IInventoryCreditStore
{
	/// <summary>Most units one version 8 row may credit.</summary>
	internal const int MaxItemCredit = 64;

	private readonly record struct ItemCredit( AccountPosition Before, string ProductId, int Held, int Quantity, Guid Receipt, Guid Reference );

	private static Entry ItemCreditEntry( AccountPosition before, string productId, int held, int quantity, Guid receipt, Guid reference ) =>
		before is null || before.Sequence >= int.MaxValue - 1 || receipt == Guid.Empty || reference == Guid.Empty
			|| !Purchase.ValidProduct( productId ) || quantity is < 1 or > MaxItemCredit || held < 0 || held > int.MaxValue - quantity
			? null
			: new()
			{
				Version = 8, Account = before.Account, Sequence = before.Sequence + 1, Receipt = receipt,
				Balance = before.Balance, Credit = 0, ProductId = productId, Amount = quantity, Reference = reference,
				InventoryDigest = Convert.ToBase64String( SHA256.HashData( JsonSerializer.SerializeToUtf8Bytes(
					new ItemCredit( before, productId, held, quantity, receipt, reference ), Options ) ) )
			};

	// Validate: the row must be exactly what ItemCreditEntry builds from the replayed position and holding.
	private static bool ValidItemCredit( Entry entry, int sequence, AccountIndex index ) =>
		sequence > 0 && index.Last is not null && entry.ProductId is { } product && entry.Amount is { } quantity
			&& entry.Reference is { } reference
			&& ItemCreditEntry( index.Last, product, index.Holdings.GetValueOrDefault( product ), quantity, entry.Receipt, reference ) == entry;

	private static void PublishItemCredit( AccountIndex index, Entry entry ) =>
		index.Holdings[entry.ProductId] = checked(index.Holdings.GetValueOrDefault( entry.ProductId ) + entry.Amount.Value);

	public Profile TryCreditItem( Profile before, string productId, int quantity, Guid receipt, Guid reference )
	{
		if ( inUse || RosterBlocked || before is null || !before.ValidFor( before.Account ) || before.Account <= 0
			|| before.Inventory is null || receipt == Guid.Empty || reference == Guid.Empty || !Purchase.ValidProduct( productId ) ) return null;

		var index = RecoverForMutation( before.Account, receipt, out var history );
		if ( index is null || index.Last != new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt )
			|| index.Cash != before.Cash
			|| index.Holdings.GetValueOrDefault( productId ) != before.Inventory.GetValueOrDefault( productId )
			|| history.Contains( receipt ) || index.Receipts.Contains( receipt ) || index.PropertyDebits.ContainsKey( receipt ) ) return null;

		var entry = ItemCreditEntry( index.Last, productId, index.Holdings.GetValueOrDefault( productId ), quantity, receipt, reference );
		if ( entry is null ) return null;
		Append( index, entry );
		return before with { Sequence = entry.Sequence, Receipt = receipt, Inventory = index.Snapshot() };
	}

	public bool HoldsReceipt( Profile before, Guid receipt )
	{
		if ( inUse || RosterBlocked || before is null || before.Account <= 0 || receipt == Guid.Empty ) return false;
		var index = RecoverForMutation( before.Account, receipt, out var history );
		return index is not null && (history.Contains( receipt ) || index.Receipts.Contains( receipt ));
	}
}

internal interface IInventoryCreditStore
{
	/// <summary>Returns a new snapshot only for a newly committed credit of <paramref name="quantity"/> units (a version 8 row).</summary>
	Profile TryCreditItem( Profile before, string productId, int quantity, Guid receipt, Guid reference );

	/// <summary>True when the account's saved history already holds the receipt, so what it names was written.</summary>
	bool HoldsReceipt( Profile before, Guid receipt );
}

internal interface IInventoryCreditSession
{
	/// <summary>A positive sequence identifies a fresh commitment. Zero means refused or repeated.</summary>
	int TryCreditItem( Guid session, Profile before, string productId, int quantity, Guid receipt, Guid reference );

	/// <summary>True when the ready account already holds the receipt. False when it does not or can't be told.</summary>
	bool HoldsItemReceipt( Guid session, Profile before, Guid receipt );
}
