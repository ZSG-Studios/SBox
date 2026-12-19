using DarkRPNext;

// Stores 94c502a (wholesale shipments with Services) and 91e8b52 (the staff screen's trade offer). StoreStock runs as it
// is: the Ordered kind holds units on the way without stocking them, counts against the cap, and turns into stock once
// through ArrivalReceipt. The host arrival path and the trade request are engine-bound and pinned as source.
static class ShipmentChecks
{
	static string Read( string name ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );

	static string Body( string text, string signature )
	{
		var start = text.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = text.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? text[start..] : text[start..end];
	}

	static bool InOrder( string text, params string[] steps )
	{
		var at = 0;
		foreach ( var step in steps )
		{
			var i = text.IndexOf( step, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + step.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		// ---- the Ordered kind (StoreStock, compiled)
		FileSystem.Data.Clear();
		const string apple = "drn.apple";
		var stock = new StoreStock( "downtown.ship1" );
		stock.Load( out _ );
		var shipment = Guid.NewGuid();
		var arrival = StoreStock.ArrivalReceipt( shipment );
		check( arrival != shipment && StoreStock.ArrivalReceipt( arrival ) == shipment && StoreStock.ArrivalReceipt( shipment ) == arrival,
			"shipments: the arrival receipt is fixed per shipment, differs from it and leads back to it" );
		check( stock.Append( StoreStockKind.Ordered, apple, 5, 3, shipment, 1 ) == StoreStockResult.Applied && stock.Units( apple ) == 0
			&& stock.Order( shipment ) is ("drn.apple", 5) && stock.OnOrder( apple ) == 5,
			"shipments: an Ordered row puts units on the way without stocking them" );
		check( stock.Append( StoreStockKind.Ordered, apple, 5, 3, shipment, 1 ) == StoreStockResult.Repeated && stock.OnOrder( apple ) == 5,
			"shipments: the same order again is Repeated" );
		check( stock.Append( StoreStockKind.Ordered, apple, 0, 3, Guid.NewGuid(), 1 ) == StoreStockResult.Refused
			&& stock.Append( StoreStockKind.Ordered, apple, StoreStock.MaxUnits - 4, 3, Guid.NewGuid(), 1 ) == StoreStockResult.Refused
			&& stock.Append( StoreStockKind.Ordered, apple, StoreStock.MaxUnits - 5, 3, Guid.NewGuid(), 1 ) == StoreStockResult.Applied,
			"shipments: an order adds at least one, and stock plus everything on the way stays within the cap" );
		var big = stock.OnOrder( apple );
		check( stock.Append( StoreStockKind.Restock, apple, 5, 0, arrival, 2 ) == StoreStockResult.Applied && stock.Units( apple ) == 5
			&& stock.Order( shipment ) is null && stock.OnOrder( apple ) == big - 5,
			"shipments: the arrival restocks by the arrival receipt and closes that order" );
		check( stock.Append( StoreStockKind.Restock, apple, 5, 0, arrival, 2 ) == StoreStockResult.Repeated && stock.Units( apple ) == 5,
			"shipments: a second arrival of the same shipment stocks nothing" );
		var again = new StoreStock( "downtown.ship1" );
		check( again.Load( out _ ) && again.Units( apple ) == 5 && again.Order( shipment ) is null && again.OnOrder( apple ) == big - 5 && again.Seen( arrival ),
			"shipments: a restart replays what is on the way and what arrived" );

		// ---- the host's arrival path (source)
		var ship = Read( "GameManager.StoreShipments.Server.cs" );
		check( InOrder( Body( ship, "private bool StockArrival( StoreArrival arrival )" ), "if ( spawn?.Stock is not { Ready: true } stock ) return false;",
				"var receipt = StoreStock.ArrivalReceipt( arrival.Shipment );", "if ( stock.Seen( receipt ) ) return true;",
				"if ( stock.Order( arrival.Shipment ) is not { } order )", "return true;",
				"stock.Append( StoreStockKind.Restock, order.Product, order.Units, 0, receipt, arrival.Actor );",
				"case StoreStockResult.Applied or StoreStockResult.Repeated:", "return true;", "case StoreStockResult.Refused:", "return true;", "default:", "return false;" ),
			"arrival: wait for a loaded store; already stocked or no order ends it; restock the ordered units by the arrival receipt; only a failed write retries" );
		check( InOrder( Body( ship, "private void AdvanceStoreShipments()" ), "if ( DarkRPNext.Services.ShipmentArrived != handler ) DarkRPNext.Services.ShipmentArrived = handler;",
				"if ( now < arrival.NextTry ) continue;", "if ( !StockArrival( arrival ) )", "if ( arrival.Tries + 1 >= 30 )", "Log.Warning(",
				"else storeArrivals.Add( arrival with { Tries = arrival.Tries + 1, NextTry = now + 10 } );" )
			&& InOrder( Body( ship, "private static void OnStoreShipmentArrived(" ), "if ( Current is not { } manager || !Networking.IsHost ) return;",
				"if ( !manager.StockArrival( arrival ) ) manager.storeArrivals.Add( arrival with { Tries = 1, NextTry = RealTime.NowDouble + 10 } );" )
			&& Read( "GameManager.Stores.Server.cs" ).Contains( "AdvanceStoreShipments();" ),
			"arrival: host only, retried every 10 s up to 30 tries, then logged for reconciling" );

		// ---- the staff screen's trade offer (91e8b52, source)
		var shared = Read( "GameManager.Stores.cs" );
		check( InOrder( Body( shared, "internal static void RequestStoreTrade( string buyer, string productId, Guid request )" ),
				"if ( request != Guid.Empty && !string.IsNullOrWhiteSpace( buyer ) && buyer.Length <= 64 && AddonMetadata.ValidId( productId ) )" )
			&& InOrder( shared, "[Rpc.Host]\n\tprivate void RequestStoreTradeOffer( string buyer, string productId, Guid request )",
				"if ( request == Guid.Empty || string.IsNullOrWhiteSpace( buyer ) || buyer.Length > 64 || !AddonMetadata.ValidId( productId ) ) return;",
				"#if SERVER", "StoreTradeOnHost( Rpc.Caller, buyer, productId, request );" ),
			"trade offer: a request id, a buyer up to 64 characters and a valid product, checked again on the host; the caller is Rpc.Caller" );
		check( InOrder( shared, "[Rpc.Broadcast( NetFlags.HostOnly )]\n\tprivate void ReceiveStoreTradeResult(", "if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;",
				"refusal <= (byte)DrnStoreRules.LastRefusal ? (DrnStoreRefusal)refusal : DrnStoreRefusal.Unavailable" ),
			"trade offer: only the asking player reads the answer; an unknown refusal reads Unavailable" );
		var trade = Read( "GameManager.StoreTrade.Server.cs" );
		var host = Body( trade, "private void StoreTradeOnHost( Connection caller, string buyerName, string productId, Guid request = default )" );
		check( InOrder( host, "if ( request == Guid.Empty ) { Reply( caller, text ?? DrnStoreRules.Reason( why ) ); return; }",
				"using ( Rpc.FilterInclude( caller ) ) ReceiveStoreTradeResult( caller.Id, request, (byte)why, productId ?? \"\", buyer ?? \"\" );" )
			&& host.Contains( "if ( matches.Count == 0 ) { Answer( DrnStoreRefusal.NoBuyer," ) && host.Contains( "if ( matches.Count > 1 ) { Answer( DrnStoreRefusal.NoBuyer," )
			&& host.Contains( "Answer( DrnStoreRefusal.NoBuyer, \"Stand next to the player you're selling to.\", buyer.DisplayName );" )
			&& !host.Contains( "Reply( caller, \"" ),
			"trade offer: the console keeps its private reply; the screen gets a refusal code, privately; no buyer, several or too far is NoBuyer" );
		check( Read( "DrnStoreSite.cs" ).Contains( "[Sync( SyncFlags.FromHost )] public int TradeDistance { get; set; } = 200;" )
			&& Read( "DrnStoreSite.cs" ).Contains( "[Sync( SyncFlags.FromHost )] public int TradeSeconds { get; set; } = 60;" )
			&& InOrder( Read( "GameManager.Stores.Server.cs" ), "site.TradeDistance = storeConfig.TradeDistance;", "site.TradeSeconds = storeConfig.TradeSeconds;" ),
			"trade offer: the store's trade reach and window reach screens from the host's store file" );
	}
}
