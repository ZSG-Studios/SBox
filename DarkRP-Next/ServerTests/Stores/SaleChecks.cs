using System.Text.RegularExpressions;
using DarkRPNext;

// Stores aa8638d, 9a8822f, dc5ae26/14e95a1/c025a97, e3c95c0 and 6ffa7aa: car prices and lots in the store file (compiled
// as it is), the gun permit, the car dealer's payment and delivery order, sale by trade and the clerk's exit (source).
static class SaleChecks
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
		const string map = "thieves.rpdowntown3t";
		string Car( string extra ) => $$"""{"Sites":[{"Id":"downtown.car_1","Kind":"car","Position":[0,0,0],"Yaw":0{{extra}}}]}""";

		// Car prices.
		var cars = StoreSites.Parse( """{"CarPrices":{"vehicles.buggy":15000,"vehicles.van":1}}""", map, out var error );
		check( cars is { CarPrices: { Count: 2 } } && error is null && cars.Cars["vehicles.buggy"] == 15000, "CarPrices reads model ids to prices" );
		check( StoreSites.Parse( StoreSites.Write( cars ), map, out _ ) is { CarPrices: { } back } && back.OrderBy( x => x.Key ).SequenceEqual( cars.CarPrices.OrderBy( x => x.Key ) ),
			"CarPrices survive Write then Parse" );
		check( StoreSites.Parse( """{"CarPrices":{"vehicles.buggy":10000000}}""", map, out _ ) is not null
			&& StoreSites.Parse( """{"CarPrices":{"vehicles.buggy":10000001}}""", map, out _ ) is null
			&& StoreSites.Parse( """{"CarPrices":{"vehicles.buggy":0}}""", map, out _ ) is null
			&& StoreSites.Parse( """{"CarPrices":{"Vehicles.Buggy":5}}""", map, out _ ) is null
			&& StoreSites.Parse( """{"CarPrices":[]}""", map, out _ ) is null, "car prices are 1..10,000,000 for valid ids; CarPrices must be an object" );
		var many = "{\"CarPrices\":{" + string.Join( ",", Enumerable.Range( 0, DrnStoreRules.MaxRows + 1 ).Select( i => $"\"vehicles.c{i}\":5" ) ) + "}}";
		var most = "{\"CarPrices\":{" + string.Join( ",", Enumerable.Range( 0, DrnStoreRules.MaxRows ).Select( i => $"\"vehicles.c{i}\":5" ) ) + "}}";
		check( DrnStoreRules.MaxRows == 48 && StoreSites.Parse( most, map, out _ ) is not null && StoreSites.Parse( many, map, out _ ) is null, "at most 48 car prices" );
		check( StoreSites.Parse( "{}", map, out _ ) is { CarPrices: null } d && d.Cars.Count > 0, "no CarPrices: the built-in list" );

		// Lot on car sites.
		var lot = StoreSites.Parse( Car( ""","Lot":{"Position":[2000,0,0],"Yaw":90,"Bays":12}""" ), map, out _ );
		check( lot?.Sites[0].Lot is { Bays: 12, Yaw: 90f } && StoreSites.Parse( StoreSites.Write( lot ), map, out _ )?.Sites[0].Lot == lot.Sites[0].Lot,
			"a car site's Lot (within 2000, Bays 12) survives Write then Parse" );
		check( StoreSites.Parse( Car( ""","Lot":{"Position":[2000.5,0,0]}""" ), map, out _ ) is null && StoreSites.Parse( Car( ""","Lot":{"Position":[0,0,0],"Bays":0}""" ), map, out _ ) is null
			&& StoreSites.Parse( Car( ""","Lot":{"Position":[0,0,0],"Bays":13}""" ), map, out _ ) is null && StoreSites.Parse( Car( ""","Lot":[0,0,0]""" ), map, out _ ) is null
			&& StoreSites.Parse( Car( ""","Lot":{"Position":[0,0]}""" ), map, out _ ) is null
			&& StoreSites.Parse( """{"Sites":[{"Id":"downtown.g","Kind":"gun","Position":[0,0,0],"Yaw":0,"Lot":{"Position":[0,0,0]}}]}""", map, out _ ) is null,
			"a Lot past 2000, with 0 or 13 bays, not an object, or on a non-car store is refused" );
		check( StoreSites.Parse( Car( ""","Lot":{"Position":[0,0,0]}""" ), map, out _ )?.Sites[0].Lot is { Bays: 1, Yaw: 0f }, "Lot defaults: one bay, yaw 0" );

		// Gun permit (off by default).
		check( StoreSites.Parse( "{}", map, out _ ) is { GunPermit: false } && StoreSites.Parse( """{"GunPermit":true}""", map, out _ ) is { GunPermit: true } on
			&& StoreSites.Parse( StoreSites.Write( on ), map, out _ ) is { GunPermit: true } && StoreSites.Parse( """{"GunPermit":"yes"}""", map, out _ ) is null,
			"GunPermit is off by default and survives Write then Parse" );
		check( DrnStoreRules.LastRefusal == DrnStoreRefusal.NoBuyer && DrnStoreRefusal.NoBuyer == DrnStoreRefusal.NoPermit + 1 && DrnStoreRules.Reason( DrnStoreRefusal.NoPermit ) is { Length: > 10 } && DrnStoreRules.Reason( DrnStoreRefusal.NoBuyer ) is { Length: > 10 },
			"NoPermit and NoBuyer (91e8b52, the last refusal) each have a sentence; the client maps anything later to Unavailable" );
		var host = Read( "GameManager.Stores.Server.cs" );
		check( Regex.IsMatch( host, @"private bool StoreNeedsPermit\( StoreSpawn spawn, Connection buyer \) =>\s*storeConfig is \{ GunPermit: true \} && spawn\?\.Spec\.Kind == DrnStoreKind\.Gun\s*&& !DarkRPNext\.Api\.Rp\.Government\.HasPermit\( buyer, ""gun"" \);" ),
			"the permit is asked only of gun stores with GunPermit on, through Rp.Government.HasPermit( buyer, \"gun\" )" );
		check( host.Contains( "if ( refusal == DrnStoreRefusal.None && StoreNeedsPermit( spawn, caller ) ) refusal = DrnStoreRefusal.NoPermit;" )
			&& host.Contains( "if ( StoreNeedsPermit( spawn, caller ) ) { Fail( DrnStoreRefusal.NoPermit ); return; }" ), "the permit is checked at quote and again at confirm" );

		// Car dealer.
		var dealer = Read( "GameManager.StoreCars.Server.cs" );
		check( InOrder( dealer, "if ( StoreBusinessStaff.DirectSale is null || site.BusinessId is null ) return DrnStoreRefusal.Unavailable;",
				"return CanGrantVehicle( caller.SteamId.Value, model ) switch", "OwnedVehicleResult.Applied => DrnStoreRefusal.None,",
				"OwnedVehicleResult.Full => DrnStoreRefusal.Capacity,", "OwnedVehicleResult.Refused => DrnStoreRefusal.NotListed,", "_ => DrnStoreRefusal.Unavailable" ),
			"car terms: no direct sale or business is Unavailable; the garage check maps Applied/Full/Refused/other before any payment" );
		var confirm = Body( dealer, "private bool StoreCarConfirmOnHost(" );
		check( InOrder( confirm, "refusal = StoreCarTerms( caller, spawn, offer.Model,", "if ( refusal != DrnStoreRefusal.None ) { Fail( refusal ); return true; }",
				"Fail( DrnStoreRefusal.Changed ); return true; }", "var (paid, threw) = StoreCarPay( pay );", "if ( threw )", "storeCarPayments.Add(",
				"StoreCarPaid( siteKey, offer.Model, cost, receipt," ),
			"car confirm: terms (garage) re-checked, unchanged offer, then one payment; an unknown state is queued, a paid sale delivers" );
		check( InOrder( Body( dealer, "private static (DrnStoreRefusal Paid, bool Threw) StoreCarPay(" ), "for ( var attempt = 0; attempt < 2; attempt++ )", "try { return (pay(), threw); }",
				"threw = true;", "return (DrnStoreRefusal.Unavailable, true);" ), "a payment is one call plus one same-receipt re-call, only after an exception" );
		check( dealer.Contains( "private const double StoreCarGrantRetrySeconds = 10;" ) && dealer.Contains( "private const int StoreCarGrantTries = 30;" )
			&& InOrder( Body( dealer, "private void RetryStoreCarPayments(" ), "if ( paid == DrnStoreRefusal.None )", "payment.Paid();",
				"if ( (paid != DrnStoreRefusal.Unavailable && !threw) || payment.Tries + 1 >= StoreCarGrantTries )", "NextTry = now + StoreCarGrantRetrySeconds" ),
			"an unknown payment is re-checked every 10 s up to 30 tries and delivers only on None" );
		check( InOrder( Body( dealer, "private static bool TryStoreCarGrant(" ), "result = OwnedVehicleResult.Failed;", "if ( result is OwnedVehicleResult.Refused or OwnedVehicleResult.Full )",
				"return result != OwnedVehicleResult.Failed;" )
			&& InOrder( Body( dealer, "private void StoreCarPaid(" ), "if ( seller != 0 )", "Append( StoreStockKind.Sold, model, -1, cost, receipt, seller )",
				"if ( !TryStoreCarGrant( grant ) ) storeCarGrants.Add(" ),
			"after payment a staffed sale writes the Sold row; only a Failed grant is retried, Refused or Full are logged" );

		// Sale by trade.
		var trade = Read( "GameManager.StoreTrade.Server.cs" );
		// bd0fac7: the trade window and reach come from the store file (TradeSeconds 10-600, TradeDistance 50-600), 60 s and 200 units by default.
		check( trade.Contains( "private float StoreTradeDistance => storeConfig?.TradeDistance ?? StoreSites.DefaultTradeDistance;" )
			&& trade.Contains( "private double StoreTradeSeconds => storeConfig?.TradeSeconds ?? StoreSites.DefaultTradeSeconds;" )
			&& StoreSites.DefaultTradeSeconds == 60 && StoreSites.DefaultTradeDistance == 200
			&& StoreSites.Parse( "{}", map, out _ ) is { TradeSeconds: 60, TradeDistance: 200 },
			"trades: 200 units, 60 s by default, read from the store file" );
		check( StoreSites.Parse( """{"TradeSeconds":10,"TradeDistance":50}""", map, out _ ) is { TradeSeconds: 10, TradeDistance: 50 } lo
			&& StoreSites.Parse( StoreSites.Write( lo ), map, out _ ) is { TradeSeconds: 10, TradeDistance: 50 }
			&& StoreSites.Parse( """{"TradeSeconds":600,"TradeDistance":600}""", map, out _ ) is { TradeSeconds: 600, TradeDistance: 600 }
			&& StoreSites.Parse( """{"TradeSeconds":9}""", map, out _ ) is null && StoreSites.Parse( """{"TradeSeconds":601}""", map, out _ ) is null
			&& StoreSites.Parse( """{"TradeDistance":49}""", map, out _ ) is null && StoreSites.Parse( """{"TradeDistance":601}""", map, out _ ) is null,
			"trades: TradeSeconds 10-600 and TradeDistance 50-600 survive Write then Parse; outside is refused" );

		// bd0fac7: DisabledProducts, ids no store on the map sells (listing and car lookups return null for them).
		check( StoreSites.Parse( "{}", map, out _ ) is { DisabledProducts: null } none && !none.Disabled( "drn.water" )
			&& StoreSites.Parse( """{"DisabledProducts":["drn.water","vehicles.van","drn.water"]}""", map, out _ ) is { } off
			&& off.DisabledProducts.SequenceEqual( new[] { "drn.water", "vehicles.van" } ) && off.Disabled( "drn.water" ) && off.Disabled( "vehicles.van" ) && !off.Disabled( "drn.bread" )
			&& StoreSites.Parse( StoreSites.Write( off ), map, out _ ) is { } back2 && back2.DisabledProducts.OrderBy( x => x, StringComparer.Ordinal ).SequenceEqual( new[] { "drn.water", "vehicles.van" } ),
			"DisabledProducts: valid ids, duplicates dropped, survives Write then Parse" );
		var ids256 = string.Join( ",", Enumerable.Range( 0, 256 ).Select( i => $"\"drn.p{i}\"" ) );
		check( StoreSites.Parse( $$"""{"DisabledProducts":[{{ids256}}]}""", map, out _ ) is { DisabledProducts.Count: 256 }
			&& StoreSites.Parse( $$"""{"DisabledProducts":[{{ids256}},"drn.p256"]}""", map, out _ ) is null
			&& StoreSites.Parse( """{"DisabledProducts":["Not An Id"]}""", map, out _ ) is null
			&& StoreSites.Parse( """{"DisabledProducts":"drn.water"}""", map, out var offError ) is null && offError == "DisabledProducts must be an array",
			"DisabledProducts: at most 256 ids; a bad id or a non-array is refused" );
		check( host.Contains( "|| price.StockLimit <= 0 || price.Cost <= 0 || storeConfig?.Disabled( id ) == true ) return null;" )
			&& host.Contains( "|| storeConfig.Disabled( id ) || VehicleSwitchedOff( id ) || !storeConfig.Cars.TryGetValue( id, out var price ) || price <= 0 ) return null;" ),
			"DisabledProducts: a disabled id is never listed (StoreListing) and no car store sells it (StoreCar)" );
		check( InOrder( Body( trade, "private void StoreTradeOnHost(" ), "StoreActor( caller, out var pawn,", ".Where( x => x.Distance <= DrnStoreRules.StaffServeDistance )",
				"if ( spawn.Spec.Kind == DrnStoreKind.Car )", "if ( spawn.Site.Mode != DrnStoreMode.Staffed )", "if ( !StoreTradeSeller( spawn, caller ) )",
				"!ReferenceEquals( c, caller )", "if ( matches.Count > 1 )", "buyerPawn.Health <= 0", "> StoreTradeDistance )",
				"storeTrades[buyer.Id] = new StoreTrade( spawn.Site.SiteKey, productId, caller.Id, RealTime.NowDouble + StoreTradeSeconds );", "using ( Rpc.FilterInclude( buyer ) )" ),
			"offering: the staff member within 600 of a staffed non-car store with CanSell, one buyer matched, alive and within 200, then a 60 s offer opened only for the buyer" );
		check( Body( trade, "private bool StoreTradeSeller(" ).Contains( "return staff.CanSell( id, seller );" ), "the offering staff member needs CanSell" );
		check( InOrder( Body( trade, "private StoreSpawn TradeStore(" ), "!storeTrades.TryGetValue( buyer.Id, out var trade ) ) return null;",
				"if ( RealTime.NowDouble > trade.Until ) { storeTrades.Remove( buyer.Id ); return null; }", "if ( trade.Site != siteKey || trade.Product != productId ) return null;",
				"spawn.Site.Mode != DrnStoreMode.Staffed || spawn.Spec.Kind == DrnStoreKind.Car ) return null;", "at.Health <= 0 || at.WorldPosition.Distance( pawn.WorldPosition ) > StoreTradeDistance",
				"at.WorldPosition.Distance( spawn.Site.WorldPosition ) > DrnStoreRules.StaffServeDistance || !StoreTradeSeller( spawn, c ) ) return null;", "seller = c;" ),
			"away from the counter only that site and product, before expiry, with the pinned seller alive, beside the buyer, in the store and still allowed" );
		check( host.Contains( "var spawn = NearStore( pawn, offer.Site ) ?? TradeStore( caller, pawn, offer.Site, id, out tradeSeller );" )
			&& host.Contains( "if ( tradeSeller is not null ) storeTrades.Remove( caller.Id );" ) && Regex.Matches( host, @"storeTrades\.(Remove\( id \)|Clear\(\))" ).Count >= 2,
			"confirm uses the trade only away from a counter; the trade goes after a buy, when the buyer leaves, and with ClearStores" );

		// Clerk exit.
		var exit = Read( "GameManager.StoreClerkExit.Server.cs" );
		check( exit.Contains( "private const float StoreClerkExitDistance = 320f;" ) && exit.Contains( "private const double StoreClerkExitSeconds = 10;" )
			&& exit.Contains( "private const float StoreClerkStuckDistance = 12f;" ) && exit.Contains( "private const double StoreClerkStuckSeconds = 2;" ), "clerk exit: 320 behind, 10 s, blocked under 12 units in 2 s" );
		check( InOrder( Body( exit, "private void StoreClerkLeave(" ), "GetAll<DrnStoreUse>(", "use.Destroy();", "if ( agent is null || Scene.NavMesh is not { IsEnabled: true } ) { go.Destroy(); return; }",
				"spawn.Spec.Position + back * StoreClerkExitDistance", "agent.MoveTo( exit );" ), "the use point goes first; no agent or nav mesh despawns; else walk out the back" );
		check( InOrder( Body( exit, "private void AdvanceLeavingClerks(" ), "<= 40f;", "if ( arrived || now >= leaving.Until || now - leaving.LastMoved >= StoreClerkStuckSeconds )", "leaving.Npc.Destroy();" ),
			"the clerk despawns on arrival within 40, after the time limit or when blocked" );
	}
}
