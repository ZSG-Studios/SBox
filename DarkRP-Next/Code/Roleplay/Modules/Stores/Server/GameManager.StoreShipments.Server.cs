using DarkRPNext;

// Wholesale stock as courier shipments (U4-09, with Services): restock charges wholesale plus Services' shipping fee under
// one receipt, posts the shipment with that receipt as its id and writes an Ordered row. When Services reports it arrived
// (courier or the store's own staff, once per id, also after a restart), the Ordered units become a Restock row whose
// receipt is StoreStock.ArrivalReceipt(id), so an arrival stocks exactly once.
public sealed partial class GameManager
{
	private sealed record StoreArrival( Guid Shipment, string Site, long Actor )
	{
		internal int Tries { get; init; }
		internal double NextTry { get; init; }
	}

	private readonly List<StoreArrival> storeArrivals = new();

	/// <summary>Services' shipping fee for <paramref name="units"/>, or null when shipments are off (restock at once).</summary>
	private static int? StoreShippingFee( int units )
	{
		try { return DarkRPNext.Services.ShippingFee( units ) is int fee and >= 0 ? fee : null; }
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] shipping fee unavailable: {error.Message}" );
			return null;
		}
	}

	private static bool StorePostShipment( StoreSpawn spawn, Guid shipment, string productId, string name, int units )
	{
		try
		{
			return spawn.Site.BusinessId is { } business && DarkRPNext.Services.PostShipment( shipment, business, spawn.Spec.Id,
				spawn.Site.DisplayTitle, spawn.Site.WorldPosition, $"{units} × {name ?? productId}" );
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] shipment {shipment:N} not posted: {error.Message}" );
			return false;
		}
	}

	/// <summary>Store tick: keep Stores registered for arrivals (static, so no old GameManager is held) and retry any arrival
	/// that couldn't be stocked yet.</summary>
	private void AdvanceStoreShipments()
	{
		Action<Guid, string, Connection> handler = OnStoreShipmentArrived;
		if ( DarkRPNext.Services.ShipmentArrived != handler ) DarkRPNext.Services.ShipmentArrived = handler;
		var now = RealTime.NowDouble;
		for ( var i = storeArrivals.Count - 1; i >= 0; i-- )
		{
			var arrival = storeArrivals[i];
			if ( now < arrival.NextTry ) continue;
			storeArrivals.RemoveAt( i );
			if ( !StockArrival( arrival ) )
			{
				if ( arrival.Tries + 1 >= 30 )
					Log.Warning( $"[drn.stores] shipment {arrival.Shipment:N} for {arrival.Site} arrived but was never stocked; reconcile the stock journal" );
				else storeArrivals.Add( arrival with { Tries = arrival.Tries + 1, NextTry = now + 10 } );
			}
		}
	}

	private static void OnStoreShipmentArrived( Guid shipment, string siteId, Connection courier )
	{
		if ( Current is not { } manager || !Networking.IsHost ) return;
		var arrival = new StoreArrival( shipment, siteId ?? "", courier?.SteamId.Value ?? 0 );
		if ( !manager.StockArrival( arrival ) ) manager.storeArrivals.Add( arrival with { Tries = 1, NextTry = RealTime.NowDouble + 10 } );
	}

	// True when done (stocked, already stocked, or nothing more can be done: logged); false to retry later.
	private bool StockArrival( StoreArrival arrival )
	{
		var spawn = storeSpawns.FirstOrDefault( x => x.Spec.Id == arrival.Site );
		if ( spawn?.Stock is not { Ready: true } stock ) return false;
		var receipt = StoreStock.ArrivalReceipt( arrival.Shipment );
		if ( stock.Seen( receipt ) ) return true;
		if ( stock.Order( arrival.Shipment ) is not { } order )
		{
			Log.Warning( $"[drn.stores] shipment {arrival.Shipment:N} arrived at {arrival.Site} with no order row; reconcile the stock journal" );
			return true;
		}
		var row = stock.Append( StoreStockKind.Restock, order.Product, order.Units, 0, receipt, arrival.Actor );
		switch ( row )
		{
			case StoreStockResult.Applied or StoreStockResult.Repeated:
				spawn.NextShelfLabel = 0;
				Log.Info( $"[drn.stores] shipment {arrival.Shipment:N} arrived at {arrival.Site}: +{order.Units} × {order.Product}" );
				return true;
			case StoreStockResult.Refused:
				Log.Warning( $"[drn.stores] shipment {arrival.Shipment:N} ({order.Units} × {order.Product}) refused by {arrival.Site}'s stock book; reconcile" );
				return true;
			default:
				return false;
		}
	}
}

public sealed partial class GameManager
{
	/// <summary>Services' static checks for a shipment to this store (b9f0b1e), asked before any fee is charged.</summary>
	private static bool StoreCanShip( StoreSpawn spawn )
	{
		try { return spawn.Site.BusinessId is { } business && DarkRPNext.Services.CanPostShipment( business, spawn.Spec.Id ); }
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] shipment check failed: {error.Message}" );
			return false;
		}
	}
}
