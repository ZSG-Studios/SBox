using DarkRPNext;

// Editor dev session for U4-05 (see DrnDevSession): the quantity review over the dev shop catalogue
// (GameManager.DevSession.Shop.cs), with the same checks as its one-unit review. Stackable dev items are the consumables
// (apple, bread, water, coffee); the medkit, notebook, gear and weapons stay at one. Never compiled with SERVER and inert
// unless DrnDevSession.Active.
public sealed partial class GameManager
{
#if !SERVER
	private readonly Dictionary<Guid, int> devShopQuantities = new();

	private static bool DevShopStackable( string productId ) =>
		DevItem( productId )?.Category is DrnItemCategories.Consumables or DrnItemCategories.Materials || DrnConsumables.TryGet( productId, out _ );

	partial void DevShopQuantityReview( Connection caller, string productId, int quantity, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		var product = devProducts.FirstOrDefault( p => p.Id == productId );
		void Refuse( string message )
		{
			DevReply( dev, message );
			using ( Rpc.FilterInclude( Connection.Local ) ) ReceiveShopRefusal( Connection.Local.Id, request, message );
		}
		if ( product is null ) { Refuse( "Listing unavailable. Check rp_shop." ); return; }
		var held = DevOwned( dev, product.Id );
		if ( held >= product.StockLimit || dev.Wallet < product.Cost )
		{
			Refuse( "Cannot buy this item. Check your balance and inventory limit." );
			return;
		}
		var maximum = DevShopStackable( product.Id )
			? (int)Math.Clamp( Math.Min( product.StockLimit - held, dev.Wallet / product.Cost ), 1, ShopQuantityMax ) : 1;
		var amount = Math.Clamp( quantity, 1, maximum );
		var quote = new DevQuote( Guid.NewGuid(), product.Id, product.Cost, Time.NowDouble + DevQuoteSeconds );
		dev.PurchaseQuote = quote;
		devShopQuantities.Clear();
		if ( amount > 1 ) devShopQuantities[quote.Code] = amount;
		using ( Rpc.FilterInclude( Connection.Local ) )
		{
			ReceiveShopQuantity( Connection.Local.Id, request, quote.Code, amount, maximum, (long)amount * product.Cost );
			ReceiveShopReview( Connection.Local.Id, request, quote.Product, quote.Cost, quote.Code );
		}
	}

	// Called after the dev confirm charged and added the first unit; adds the rest one at a time, each re-checked
	// against the wallet and stock limit like the host's per-unit loop.
	partial void DevShopQuoteCompleted( Guid code, string productId, int cost, ref string message )
	{
		if ( !devShopQuantities.Remove( code, out var amount ) || amount <= 1 ) return;
		if ( DevSessionFor( Connection.Local ) is not { } dev ) return;
		var product = devProducts.FirstOrDefault( p => p.Id == productId );
		if ( product is null || !DevShopStackable( productId ) ) return;
		var bought = 1;
		string reason = null;
		while ( bought < amount )
		{
			if ( DevOwned( dev, productId ) >= product.StockLimit ) { reason = "Inventory limit reached."; break; }
			if ( dev.Wallet < cost ) { reason = "Not enough money."; break; }
			dev.Wallet -= cost;
			dev.Inventory[productId] = DevOwned( dev, productId ) + 1;
			bought++;
		}
		if ( bought > 1 )
		{
			dev.InventoryRevision++;
			DevPushJob( dev, Player.FindLocalPlayer() );
		}
		var total = (long)bought * cost;
		message = reason is null
			? $"Bought {bought} × {productId} for {DrnMoney.Text( total )}. See rp_inventory."
			: $"Bought {bought} of {amount} × {productId} for {DrnMoney.Text( total )}. {reason} See rp_inventory.";
	}
#endif
}
