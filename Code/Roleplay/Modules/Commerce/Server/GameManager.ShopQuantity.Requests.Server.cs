using DarkRPNext;

// U4-05 shop quantities on the host (Server APIs). Implements Server's hooks in GameManager.Purchases.Server.cs:
// ShopQuoteIssued fixes the quantity of a fresh M-menu quote; ShopQuoteCompleted, after Server's own checks committed the
// first unit, buys the rest one unit at a time. Before each extra unit it re-checks the buyer session, settings, listing,
// approval, limits and addon purchase rules, then commits through Accounts.TryPurchase with a fresh receipt and publishes
// PurchaseEvents, exactly as the first unit. It stops at the first refusal; nothing is duplicated or lost.
public sealed partial class GameManager
{
	private sealed record ShopQuantityPending( Guid Session, Guid Request, int Quantity, double Created );
	private readonly Dictionary<Guid, ShopQuantityPending> shopQuantityRequests = new();
	private readonly Dictionary<Guid, ShopQuantityPending> shopQuantityQuotes = new();

	private void ShopQuantityReview( Connection caller, string productId, int quantity, Guid request )
	{
		if ( caller is null ) return;
		PruneShopQuantities();
		shopQuantityRequests[caller.Id] = new( caller.Id, request, quantity, RealTime.NowDouble );
		IssuePurchaseQuote( caller, productId, request );
		shopQuantityRequests.Remove( caller.Id );
	}

	private void PruneShopQuantities()
	{
		var now = RealTime.NowDouble;
		foreach ( var key in shopQuantityQuotes.Where( x => now - x.Value.Created >= PurchaseQuotes.Lifetime + 5 ).Select( x => x.Key ).ToArray() )
			shopQuantityQuotes.Remove( key );
	}

	/// <summary>Food, drink, ammo and materials stack; everything else is bought one at a time.</summary>
	internal static bool ShopStackable( string productId )
	{
		if ( string.IsNullOrEmpty( productId ) ) return false;
		var meal = DrnConsumables.TryGet( productId, out _ );
		var item = DrnItems.Resolve( productId, meal );
		if ( item.Category is DrnItemCategories.Consumables or DrnItemCategories.Materials ) return true;
		var name = productId[(productId.LastIndexOf( '.' ) + 1)..];
		return item.Category is not (DrnItemCategories.Weapons or DrnItemCategories.Armor or DrnItemCategories.Gear or DrnItemCategories.Tools)
			&& name.StartsWith( "ammo", StringComparison.Ordinal );
	}

	/// <summary>The most units <paramref name="buyer"/> could buy now: stack limit, free room, funds; 1 for single-unit items.</summary>
	private static int ShopQuantityLimit( Profile buyer, RpSettings settings, string productId, ShopPrice price )
	{
		if ( buyer is null || settings is null || price.Cost <= 0 || !ShopStackable( productId ) ) return 1;
		long max = ShopQuantityMax;
		var held = buyer.Inventory.GetValueOrDefault( productId );
		max = Math.Min( max, PurchaseQuotes.StackLimit( price, settings ) - (long)held );
		var room = PurchaseQuotes.FreeRoom( buyer, settings );
		max = Math.Min( max, room.Units );
		max = Math.Min( max, ((long)buyer.Balance + buyer.Cash) / price.Cost );
		return (int)Math.Clamp( max, 1, ShopQuantityMax );
	}

	partial void ShopQuoteIssued( Connection caller, Guid request, PurchaseQuote quote )
	{
		if ( caller is null || quote is null || request == Guid.Empty ) return;
		var asked = shopQuantityRequests.TryGetValue( caller.Id, out var pending ) && pending.Request == request ? pending.Quantity : 1;
		var maximum = ShopQuantityLimit( quote.Buyer, quote.Settings, quote.Product.Id, quote.Price );
		var quantity = Math.Clamp( asked, 1, maximum );
		shopQuantityQuotes.Remove( quote.Code );
		if ( quantity > 1 ) shopQuantityQuotes[quote.Code] = new( caller.Id, request, quantity, RealTime.NowDouble );
		// Inside Server's FilterInclude( caller ) block, so this goes to the caller only, before the review.
		ReceiveShopQuantity( caller.Id, request, quote.Code, quantity, maximum, (long)quantity * quote.Price.Cost );
	}

	partial void ShopQuoteCompleted( Connection caller, PurchaseQuote quote, ProductDefinition product, ShopPrice price, ref string message )
	{
		if ( caller is null || quote is null || !shopQuantityQuotes.Remove( quote.Code, out var entry )
			|| entry.Session != caller.Id || entry.Quantity <= 1 ) return;
		var session = sessions.GetValueOrDefault( caller.Id );
		var settings = RpConfig.Current;
		var bought = 1;
		string reason = null;
		for ( var unit = 1; unit < entry.Quantity; unit++ )
		{
			if ( !IsActiveBuyer( caller ) || !ReferenceEquals( session, sessions.GetValueOrDefault( caller.Id ) ) ) { reason = "Your session changed."; break; }
			if ( !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( settings, quote.Settings ) ) { reason = "Server settings changed."; break; }
			var shop = ShopStartup.Get( Scene );
			if ( shop is null || !ReferenceEquals( quote.Approval, shop.ApprovalIdentity( product.Id ) )
				|| !ReferenceEquals( quote.Registration, CompiledProducts.Find( product.Id ) )
				|| !shop.TryGet( product.Id, out var current, out var terms ) || current != product || terms != price )
			{ reason = "The listing changed."; break; }
			var buyer = Accounts.Get( caller.Id );
			if ( buyer is null ) { reason = "Your profile is unavailable."; break; }
			if ( PurchaseLimitReason( buyer, settings, product.Id, price.Cost ) is string limit ) { reason = limit; break; }
			if ( (long)buyer.Balance + buyer.Cash < price.Cost ) { reason = "Insufficient funds for this item."; break; }
			var held = buyer.Inventory.GetValueOrDefault( product.Id );
			if ( held >= PurchaseQuotes.StackLimit( price, settings ) ) { reason = "This product has reached its limit."; break; }
			bool allowed;
			checkingPurchase = true;
			try { allowed = PurchaseAdmissionRules.CanBuy( Scene, caller, product.Id, price.Cost, held ); }
			finally { checkingPurchase = false; }
			if ( !allowed || !IsActiveBuyer( caller ) || !ReferenceEquals( buyer, Accounts.Get( caller.Id ) ) ) { reason = "The rest was declined."; break; }

			var receipt = Guid.NewGuid();
			bool purchased;
			try { purchased = Accounts.TryPurchase( caller.Id, product.Id, price.Cost, PurchaseQuotes.StackLimit( price, settings ), receipt ); }
			catch ( Exception error )
			{
				// A complete row may exist despite a failed acknowledgement: close the session like the first unit does.
				Log.Error( error );
				ProfileUnavailable( caller );
				reason = "Storage did not confirm the next unit. Check rp_inventory before buying again.";
				break;
			}
			if ( !purchased ) { reason = "The rest was declined."; break; }
			var committed = Accounts.Get( caller.Id );
			if ( committed is null || committed.Receipt != receipt || committed.Inventory.GetValueOrDefault( product.Id ) != held + 1 )
			{
				bought++;
				reason = "Check rp_inventory.";
				break;
			}
			checkingPurchase = true;
			try { PurchaseEvents.Publish( Scene, new( committed.Account, receipt, product.Id, price.Cost, committed.Inventory[product.Id] ) ); }
			finally { checkingPurchase = false; }
			bought++;
		}
		message = bought == entry.Quantity
			? $"Bought {bought} × {product.Id} for ${(long)bought * price.Cost}. See rp_inventory."
			: $"Bought {bought} of {entry.Quantity} × {product.Id} for ${(long)bought * price.Cost}. {reason} See rp_inventory.";
	}
}
