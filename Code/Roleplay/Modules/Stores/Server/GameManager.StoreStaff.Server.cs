using DarkRPNext;

// Staff running a store (Business-Plan §2, "Player-run"): rp_store_stock, rp_store_restock, rp_store_price,
// rp_store_shelf and rp_store_unshelf. The actor is Rpc.Caller's own live pawn within StaffServeDistance of the store's
// counter; Business decides what they may do (IStoreStaffBusiness: Stock or Prices permission, on duty). Wholesale
// stock is paid from the business account at the shop's base price, then journaled by the same receipt; staff prices
// stay between the base price and base + StaffMaxMarkup%. Shelves are saved in darkrp/stores/<map>.json.
public sealed partial class GameManager
{
	private const int StoreMaxRestock = 500;

	private void StoreStaffOnHost( Connection caller, string action, string productId, int amount )
	{
		var refusal = StoreActor( caller, out var pawn, out _, out _ );
		if ( refusal == DrnStoreRefusal.Busy ) return;
		if ( refusal != DrnStoreRefusal.None ) { StoreSayReason( caller, refusal ); return; }
		var spawn = storeSpawns.Where( x => x.Site.IsValid() && x.Site.Scene == Scene )
			.Select( x => (Spawn: x, Distance: x.Site.WorldPosition.Distance( pawn.WorldPosition )) )
			.Where( x => x.Distance <= DrnStoreRules.StaffServeDistance )
			.OrderBy( x => x.Distance ).Select( x => x.Spawn ).FirstOrDefault();
		if ( spawn is null ) { StoreSay( caller, "standInStore" ); return; }
		var staff = StoreBusinessStaff.Current;
		var id = spawn.Site.BusinessId;
		if ( staff is null || id is null ) { StoreSayReason( caller, DrnStoreRefusal.Unavailable ); return; }

		bool Allowed( Func<IStoreStaffBusiness, bool> check )
		{
			try { return check( staff ); }
			catch ( Exception error )
			{
				Log.Error( error );
				return false;
			}
		}
		switch ( action )
		{
			case "stock":
				if ( !Allowed( s => s.CanStock( id, caller ) ) && !Allowed( s => s.CanPrice( id, caller ) ) ) { NoStorePermission( caller ); return; }
				StoreStockList( caller, spawn );
				return;
			case "restock":
				if ( !Allowed( s => s.CanStock( id, caller ) ) ) { NoStorePermission( caller ); return; }
				StoreRestock( caller, spawn, staff, productId, amount );
				return;
			case "price":
				if ( !Allowed( s => s.CanPrice( id, caller ) ) ) { NoStorePermission( caller ); return; }
				StoreSetPrice( caller, spawn, productId, amount );
				return;
			case "shelf":
				if ( !Allowed( s => s.CanStock( id, caller ) ) ) { NoStorePermission( caller ); return; }
				StorePlaceShelf( caller, pawn, spawn, productId );
				return;
			case "unshelf":
				if ( !Allowed( s => s.CanStock( id, caller ) ) ) { NoStorePermission( caller ); return; }
				StoreRemoveShelf( caller, pawn, spawn );
				return;
		}
	}

	private void NoStorePermission( Connection caller ) => StoreSay( caller, "noPermission" );

	// As Reply (the same private channel and status line), but the client words it: note is a message key and its values.
	private void StoreSay( Connection owner, params string[] note )
	{
		if ( !ProfileReady( owner ) || !owner.IsActive || !Connection.All.Contains( owner ) ) return;
		var ticket = sessions[owner.Id].Route.Ticket;
		using ( Rpc.FilterInclude( owner ) ) ReceiveStoreMessage( owner.Id, ticket, ReplyStatus( owner ), note );
		PublishCourierGuide( owner );
	}

	private void StoreSayReason( Connection owner, DrnStoreRefusal why ) => StoreSay( owner, "reason", ((int)why).ToString() );

	private bool StoreStockReady( Connection caller, StoreSpawn spawn )
	{
		if ( spawn.Stock is { Ready: true } ) return true;
		StoreSay( caller, "stockUnreadable" );
		return false;
	}

	// Every product this store may sell (its exact list or its kind's approved products), plus anything still in stock.
	private List<DrnStoreStockRow> StoreStockRows( StoreSpawn spawn )
	{
		var rows = new List<DrnStoreStockRow>();
		var shop = ShopStartup.Get( Scene );
		if ( shop is null || spawn.Stock is not { Ready: true } stock ) return rows;
		ProductCatalog products;
		checkingPurchase = true;
		try { if ( !shop.TryGetApprovedProducts( out products ) ) return rows; }
		finally { checkingPurchase = false; }
		var ids = (spawn.Spec.Kind == DrnStoreKind.Car ? StoreCarIds( spawn )
				: spawn.Spec.Products is { Count: > 0 } list ? list : products.Products.Select( x => x.Id ))
			.Concat( stock.Stocked ).Distinct( StringComparer.Ordinal );
		foreach ( var id in ids )
		{
			if ( StoreItem( shop, spawn, id ) is not { } item ) continue;
			var basePrice = item.Base;
			var max = StaffPriceCeiling( basePrice ) ?? basePrice;
			var price = Math.Clamp( stock.StaffPrice( id ) ?? DrnStoreRules.Price( basePrice, spawn.Site.Markup ) ?? basePrice, basePrice, max );
			rows.Add( new DrnStoreStockRow( id, item.Name, basePrice, price, max, stock.Units( id ) ) );
			if ( rows.Count == DrnStoreRules.MaxRows ) break;
		}
		return rows;
	}

	private void StoreStockList( Connection caller, StoreSpawn spawn )
	{
		if ( !StoreStockReady( caller, spawn ) ) return;
		var lines = StoreStockRows( spawn ).Where( x => x.Stock > 0 || spawn.Shelves.Any( s => s.IsValid() && s.ProductId == x.ProductId ) )
			.Select( x => $"{x.ProductId} · {x.Stock:N0} left · {DrnMoney.Text( x.Price )} (base {DrnMoney.Text( x.BasePrice )}, up to {DrnMoney.Text( x.MaxPrice )})" ).ToList();
		Reply( caller, lines.Count == 0
			? $"{spawn.Site.DisplayTitle} has no stock. Buy some on the store screen."
			: $"{spawn.Site.DisplayTitle} stock:\n" + string.Join( "\n", lines ) );
	}

	// Pay wholesale at the base price from the business account, then journal the units by the same receipt.
	private DrnStoreRefusal StoreRestockCore( Connection caller, StoreSpawn spawn, IStoreStaffBusiness staff, string productId, int units,
		out string[] note )
	{
		note = null;
		if ( spawn.Stock is not { Ready: true } ) return DrnStoreRefusal.Unavailable;
		if ( StoreItem( ShopStartup.Get( Scene ), spawn, productId ) is not { } item ) return DrnStoreRefusal.NotListed;
		if ( units is < 1 or > StoreMaxRestock
			|| spawn.Stock.Units( productId ) + (long)spawn.Stock.OnOrder( productId ) + units > StoreStock.MaxUnits )
		{
			note = new[] { "restockRange", $"{StoreMaxRestock}", $"{StoreStock.MaxUnits:N0}" };
			return DrnStoreRefusal.OutOfBounds;
		}
		// Shop products travel as a courier shipment when Services runs shipments (U4-09): the fee is added to the wholesale
		// charge under the same receipt, and the units arrive later. Cars never ship.
		var fee = spawn.Spec.Kind == DrnStoreKind.Car || !StoreCanShip( spawn ) ? null : StoreShippingFee( units );
		var total = (long)item.Base * units + (fee ?? 0);
		if ( total > int.MaxValue ) return DrnStoreRefusal.OutOfBounds;
		var receipt = Guid.NewGuid();
		bool paid;
		try { paid = staff.PayWholesale( spawn.Site.BusinessId, caller, (int)total, receipt ); }
		catch ( Exception error )
		{
			Log.Error( error );
			paid = false;
		}
		// A payment that threw may have landed. Ask once more by the same receipt; if it is still unknown, the store tick keeps
		// asking and stocks the units at once when it proves paid.
		if ( !paid && StoreBusiness.Current.Unsettled( receipt ) )
		{
			var (site, business, account, unitCost) = (spawn.Site.SiteKey, spawn.Site.BusinessId, caller.SteamId.Value, item.Base);
			DrnStoreRefusal Again() => staff.PayWholesale( business, caller, (int)total, receipt ) ? DrnStoreRefusal.None
				: StoreBusiness.Current.Unsettled( receipt ) ? DrnStoreRefusal.Unavailable : DrnStoreRefusal.BusinessFunds;
			var (settled, threw) = StoreCarPay( Again );
			paid = settled == DrnStoreRefusal.None;
			if ( threw || settled == DrnStoreRefusal.Unavailable )
			{
				storeCarPayments.Add( new StoreCarPayment( Again, () =>
				{
					var late = SpawnFor( site )?.Stock?.Append( StoreStockKind.Restock, productId, units, unitCost, receipt, account ) ?? StoreStockResult.Failed;
					if ( late is not (StoreStockResult.Applied or StoreStockResult.Repeated) )
						Log.Warning( $"[drn.stores] wholesale ${total} for receipt {receipt:N} ({units} x {productId}) paid but not stocked: {late}; reconcile the stock journal" );
				}, receipt, (int)total, $"wholesale {units} x {productId}" ) { NextTry = RealTime.NowDouble + StoreCarGrantRetrySeconds } );
				note = new[] { "paymentChecking" };
				return DrnStoreRefusal.Unavailable;
			}
		}
		if ( !paid )
		{
			note = new[] { "businessCantPay", DrnMoney.Number( total ) };
			return DrnStoreRefusal.BusinessFunds;
		}
		if ( fee is not null && StorePostShipment( spawn, receipt, productId, item.Name, units ) )
		{
			var order = spawn.Stock.Append( StoreStockKind.Ordered, productId, units, item.Base, receipt, caller.SteamId.Value );
			if ( order != StoreStockResult.Applied )
				Log.Warning( $"[drn.stores] shipment {receipt:N} ({spawn.Spec.Id} {units} × {productId}) paid and posted but its order row was not written: {order}; "
					+ "its arrival can't be stocked automatically; reconcile the stock journal" );
			Log.Info( $"[drn.stores] {caller.SteamId.Value} ordered {units} × {productId} for {spawn.Spec.Id}: ${total} with ${fee} shipping, shipment {receipt:N}" );
			note = new[] { "ordered", $"{units:N0}", item.Name, DrnMoney.Number( total ), DrnMoney.Number( fee ?? 0 ) };
			return DrnStoreRefusal.None;
		}
		if ( fee is not null )
			Log.Warning( $"[drn.stores] shipment {receipt:N} for {spawn.Spec.Id} was refused after ${fee} shipping was charged; stocked at once instead" );
		var row = spawn.Stock.Append( StoreStockKind.Restock, productId, units, item.Base, receipt, caller.SteamId.Value );
		if ( row != StoreStockResult.Applied )
		{
			Log.Warning( $"[drn.stores] wholesale ${total} for receipt {receipt:N} ({spawn.Spec.Id} {units} × {productId}) paid but not stocked: {row}; reconcile the stock journal" );
			note = new[] { "paidNotRecorded" };
			return DrnStoreRefusal.Unavailable;
		}
		Log.Info( $"[drn.stores] {caller.SteamId.Value} restocked {units} × {productId} at {spawn.Spec.Id} for ${total}" );
		spawn.NextShelfLabel = 0;
		note = new[] { "bought", $"{units:N0}", item.Name, DrnMoney.Number( total ), $"{spawn.Stock.Units( productId ):N0}" };
		return DrnStoreRefusal.None;
	}

	private DrnStoreRefusal StorePriceCore( Connection caller, StoreSpawn spawn, string productId, int price, out string[] note )
	{
		note = null;
		if ( spawn.Stock is not { Ready: true } ) return DrnStoreRefusal.Unavailable;
		if ( StoreItem( ShopStartup.Get( Scene ), spawn, productId ) is not { } item ) return DrnStoreRefusal.NotListed;
		var ceiling = StaffPriceCeiling( item.Base ) ?? item.Base;
		if ( price < item.Base || price > ceiling )
		{
			note = new[] { "priceRange", DrnMoney.Number( item.Base ), DrnMoney.Number( ceiling ) };
			return DrnStoreRefusal.OutOfBounds;
		}
		if ( spawn.Stock.Append( StoreStockKind.Price, productId, 0, price, Guid.NewGuid(), caller.SteamId.Value ) != StoreStockResult.Applied )
			return DrnStoreRefusal.Unavailable;
		Log.Info( $"[drn.stores] {caller.SteamId.Value} priced {productId} at ${price} in {spawn.Spec.Id}" );
		spawn.NextShelfLabel = 0;
		note = new[] { "priceSet", item.Name, DrnMoney.Number( price ) };
		return DrnStoreRefusal.None;
	}

	private void StoreRestock( Connection caller, StoreSpawn spawn, IStoreStaffBusiness staff, string productId, int units )
	{
		if ( !StoreStockReady( caller, spawn ) ) return;
		var refusal = StoreRestockCore( caller, spawn, staff, productId, units, out var note );
		if ( note is null ) StoreSayReason( caller, refusal ); else StoreSay( caller, note );
	}

	private void StoreSetPrice( Connection caller, StoreSpawn spawn, string productId, int price )
	{
		if ( !StoreStockReady( caller, spawn ) ) return;
		var refusal = StorePriceCore( caller, spawn, productId, price, out var note );
		if ( note is null ) StoreSayReason( caller, refusal ); else StoreSay( caller, note );
	}

	// ---------------------------------------------------------------- structured requests (store screen, manager page)

	private bool StoreStaffCheck( IStoreStaffBusiness staff, Func<IStoreStaffBusiness, bool> check )
	{
		try { return check( staff ); }
		catch ( Exception error )
		{
			Log.Error( error );
			return false;
		}
	}

	// The caller's own ready session; no range to a counter (the manager page works from anywhere). Business decides.
	private StoreSpawn StoreForBusiness( Connection caller, string business, out IStoreStaffBusiness staff, out DrnStoreRefusal refusal )
	{
		staff = StoreBusinessStaff.Current;
		refusal = StoreActor( caller, out _, out _, out _ );
		if ( refusal == DrnStoreRefusal.NotAlive ) refusal = DrnStoreRefusal.None;
		if ( refusal != DrnStoreRefusal.None ) return null;
		var spawn = storeSpawns.FirstOrDefault( x => x.Site.IsValid() && x.Site.Scene == Scene && x.Site.BusinessId == business );
		if ( spawn is null || staff is null ) refusal = DrnStoreRefusal.Unavailable;
		else if ( spawn.Stock is not { Ready: true } ) refusal = DrnStoreRefusal.Unavailable;
		return refusal == DrnStoreRefusal.None ? spawn : null;
	}

	partial void LogStoreResult( Connection caller, DrnStoreRefusal refusal, string productId );
	private void SendStoreStaffResult( Connection caller, Guid request, DrnStoreRefusal refusal, string productId )
	{
		LogStoreResult( caller, refusal, productId );
		if ( refusal == DrnStoreRefusal.Busy || caller is null || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) ) ReceiveStoreStaffResult( caller.Id, request, (byte)refusal, productId ?? "" );
	}

	private void StoreStockListOnHost( Connection caller, string business, Guid request )
	{
		var spawn = StoreForBusiness( caller, business, out var staff, out var refusal );
		if ( spawn is not null && !StoreStaffCheck( staff, s => s.CanStock( business, caller ) ) && !StoreStaffCheck( staff, s => s.CanPrice( business, caller ) ) )
			refusal = DrnStoreRefusal.NoPermission;
		if ( refusal != DrnStoreRefusal.None ) { SendStoreStaffResult( caller, request, refusal, "" ); return; }
		using ( Rpc.FilterInclude( caller ) ) ReceiveStoreStock( caller.Id, request, business, DrnStoreRules.PackStock( StoreStockRows( spawn ) ) );
	}

	private void StoreStockChangeOnHost( Connection caller, string action, string business, string productId, int amount, Guid request )
	{
		var spawn = StoreForBusiness( caller, business, out var staff, out var refusal );
		if ( spawn is not null && !StoreStaffCheck( staff, s => action == "restock" ? s.CanStock( business, caller ) : s.CanPrice( business, caller ) ) )
			refusal = DrnStoreRefusal.NoPermission;
		if ( refusal == DrnStoreRefusal.None )
			refusal = action == "restock"
				? StoreRestockCore( caller, spawn, staff, productId, amount, out _ )
				: StorePriceCore( caller, spawn, productId, amount, out _ );
		SendStoreStaffResult( caller, request, refusal, productId );
	}

	private void StorePlaceShelf( Connection caller, Player pawn, StoreSpawn spawn, string productId )
	{
		if ( !StoreSiteSaved( spawn ) ) { Reply( caller, "This store comes from an addon, so its shelves can't be saved." ); return; }
		if ( StoreItem( ShopStartup.Get( Scene ), spawn, productId ) is null )
		{
			Reply( caller, DrnStoreRules.Reason( DrnStoreRefusal.NotListed ) );
			return;
		}
		// The saved site, not the spawned one: an edit since the last tick is already in it.
		var saved = storeConfig.Sites.FirstOrDefault( x => x.Id == spawn.Spec.Id ) ?? spawn.Spec;
		var shelves = saved.Shelves ?? Array.Empty<StoreShelfSpec>();
		if ( shelves.Count >= StoreSites.MaxShelves ) { Reply( caller, $"A store has at most {StoreSites.MaxShelves} shelves." ); return; }
		var eye = pawn.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 300f ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || hit.Normal.z < 0.7f ) { Reply( caller, "Look at the floor within 3 m where the shelf should stand." ); return; }
		if ( !(hit.HitPosition.Distance( saved.Position ) <= DrnStoreRules.StaffServeDistance) )
		{
			Reply( caller, "Shelves stand inside the store, near its counter." );
			return;
		}
		// The shelf faces the staff member placing it: that side is where customers browse.
		var toward = (pawn.WorldPosition - hit.HitPosition).WithZ( 0 );
		var yaw = toward.Length > 1f ? Rotation.LookAt( toward.Normal ).Yaw() : eye.Rotation.Yaw() + 180f;
		var next = saved with { Shelves = shelves.Append( new StoreShelfSpec( productId, hit.HitPosition, yaw ) ).ToArray() };
		SaveStoreShelves( caller, spawn.Spec.Id, next.Shelves,
			$"Placed a {productId} shelf in {spawn.Spec.Id}." );
	}

	private void StoreRemoveShelf( Connection caller, Player pawn, StoreSpawn spawn )
	{
		if ( !StoreSiteSaved( spawn ) ) { Reply( caller, "This store comes from an addon, so its shelves can't be saved." ); return; }
		var eye = pawn.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * DrnStoreRules.UseDistance ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		var shelf = hit.Hit && hit.GameObject.IsValid() ? spawn.Shelves.FirstOrDefault( x => x.IsValid()
			&& (hit.GameObject == x.GameObject || hit.GameObject.IsAncestor( x.GameObject )) ) : null;
		var saved = storeConfig.Sites.FirstOrDefault( x => x.Id == spawn.Spec.Id ) ?? spawn.Spec;
		var shelves = saved.Shelves ?? Array.Empty<StoreShelfSpec>();
		// The saved shelf it was spawned from: same product, at its spot. One already removed matches nothing.
		var index = shelf is null ? -1 : shelves.Select( ( x, i ) => (x, i) ).Where( x => x.x.Product == shelf.ProductId && x.x.Position.Distance( shelf.WorldPosition ) <= 4f )
			.OrderBy( x => x.x.Position.Distance( shelf.WorldPosition ) ).Select( x => x.i ).DefaultIfEmpty( -1 ).First();
		if ( index < 0 ) { Reply( caller, "Look at one of this store's shelves to remove it." ); return; }
		var next = saved with { Shelves = shelves.Where( ( _, i ) => i != index ).ToArray() };
		SaveStoreShelves( caller, spawn.Spec.Id, next.Shelves,
			$"Removed the {shelves[index].Product} shelf from {spawn.Spec.Id}." );
	}
}
