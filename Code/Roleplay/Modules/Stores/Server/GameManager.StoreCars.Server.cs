using DarkRPNext;

// The car dealer (Business-Plan §2, step 5). A car store sells the priced cars (store file CarPrices) into the buyer's
// garage; they take a car out from M → Garage. Cars aren't Shop items, so the money goes through Business in one entry
// by the sale receipt (IStoreDirectSale: PayNpcSale for the NPC, PaySale for staff; the buyer pays cash first, then
// bank). Then Vehicles' GrantVehicle adds the car by the same receipt, so a retried grant never adds a second car. The
// buyer's garage room is checked before charging; a grant that fails for storage is retried every 10 s.
public sealed partial class GameManager
{
	private const double StoreCarQuoteSeconds = 30;
	private const double StoreCarGrantRetrySeconds = 10;
	private const int StoreCarGrantTries = 30;

	private sealed record StoreCarOffer( Guid Code, Guid Site, string SiteId, string Model, int Base, int Cost, DrnStoreMode Mode,
		string BusinessId, Guid Seller, double Expires );

	private sealed record StoreCarGrant( long Account, string Model, Guid Receipt, long Actor, string What )
	{
		internal int Tries { get; init; } = 1;
		internal double NextTry { get; init; }
	}

	private readonly Dictionary<Guid, StoreCarOffer> storeCarOffers = new();
	private readonly List<StoreCarGrant> storeCarGrants = new();

	private List<DrnStoreRow> StoreCarRows( StoreSpawn spawn, Connection buyer )
	{
		var rows = new List<DrnStoreRow>();
		if ( buyer is null || !StoreSells( spawn.Site.Mode ) ) return rows;
		// Limit and Held describe the garage: a full garage shows every row as held to the limit, so the screen disables it.
		var staffed = spawn.Site.Mode == DrnStoreMode.Staffed;
		foreach ( var id in staffed ? spawn.Stock?.Stocked ?? Enumerable.Empty<string>() : StoreCarIds( spawn ) )
		{
			if ( StoreCar( spawn, id ) is not { } car || StoreSellPrice( spawn, car.Base, id ) is not int cost ) continue;
			var full = CanGrantVehicle( buyer.SteamId.Value, id ) == OwnedVehicleResult.Full;
			rows.Add( new DrnStoreRow( id, car.Model.Name, cost, OwnedVehicleLimit, full ? OwnedVehicleLimit : 0, staffed ? spawn.Stock.Units( id ) : -1 ) );
			if ( rows.Count == DrnStoreRules.MaxRows ) break;
		}
		return rows;
	}

	// The caller is checked (StoreActor, NearStore) by StoreQuoteOnHost before it routes a car store here.
	private void StoreCarQuoteOnHost( Connection caller, StoreSpawn spawn, string model, Guid request )
	{
		storeCarOffers.Remove( caller.Id );
		var refusal = StoreCarTerms( caller, spawn, model, out var car, out var cost, out var seller );
		if ( refusal != DrnStoreRefusal.None ) { SendStoreRefusal( caller, request, refusal ); return; }
		var code = Guid.NewGuid();
		storeCarOffers[caller.Id] = new StoreCarOffer( code, spawn.Site.SiteKey, spawn.Spec.Id, model, car.Base, cost, spawn.Site.Mode,
			spawn.Site.BusinessId, seller?.Id ?? Guid.Empty, RealTime.NowDouble + StoreCarQuoteSeconds );
		using ( Rpc.FilterInclude( caller ) ) ReceiveStoreReview( caller.Id, request, model, cost, code );
	}

	// Everything a car sale needs now: the store sells, the car is listed and priced, Business can take the money, staff
	// serve when staffed, and the buyer's garage has room.
	private DrnStoreRefusal StoreCarTerms( Connection caller, StoreSpawn spawn, string model, out (OwnedVehicleModel Model, int Base) car,
		out int cost, out Connection seller )
	{
		car = default;
		cost = 0;
		seller = null;
		var site = spawn.Site;
		if ( !StoreSells( site.Mode ) ) return DrnStoreRefusal.Closed;
		if ( StoreCar( spawn, model ) is not { } listed ) return DrnStoreRefusal.NotListed;
		car = listed;
		if ( StoreBusinessStaff.DirectSale is null || site.BusinessId is null ) return DrnStoreRefusal.Unavailable;
		var staffed = site.Mode == DrnStoreMode.Staffed;
		if ( staffed && (seller = StoreSeller( spawn, caller )) is null ) return DrnStoreRefusal.NoStaff;
		if ( StoreSellPrice( spawn, listed.Base, model ) is not int price ) return staffed ? DrnStoreRefusal.OutOfStock : DrnStoreRefusal.NotListed;
		cost = price;
		// Vehicles' read-only check: room in the garage and a known model. GrantVehicle still decides after payment.
		return CanGrantVehicle( caller.SteamId.Value, model ) switch
		{
			OwnedVehicleResult.Applied => DrnStoreRefusal.None,
			OwnedVehicleResult.Full => DrnStoreRefusal.Capacity,
			OwnedVehicleResult.Refused => DrnStoreRefusal.NotListed,
			_ => DrnStoreRefusal.Unavailable
		};
	}

	/// <summary>True when <paramref name="code"/> is a car offer (answered here), false to let the product path answer.</summary>
	private bool StoreCarConfirmOnHost( Connection caller, Guid code )
	{
		if ( caller is null || !storeCarOffers.TryGetValue( caller.Id, out var offer ) || offer.Code != code ) return false;
		storeCarOffers.Remove( caller.Id );
		void Fail( DrnStoreRefusal why ) => SendStorePurchase( caller, code, false, why, offer.Model );

		var refusal = StoreActor( caller, out var pawn, out _, out _ );
		if ( refusal == DrnStoreRefusal.Busy ) storeNextRequest.Remove( caller.Id );
		if ( refusal == DrnStoreRefusal.Busy ) refusal = StoreActor( caller, out pawn, out _, out _ );
		if ( refusal != DrnStoreRefusal.None ) { Fail( refusal ); return true; }
		if ( RealTime.NowDouble > offer.Expires ) { Fail( DrnStoreRefusal.QuoteExpired ); return true; }
		if ( NearStore( pawn, offer.Site ) is not { } spawn ) { Fail( DrnStoreRefusal.TooFar ); return true; }
		if ( spawn.Site.Mode != offer.Mode || !StoreSells( spawn.Site.Mode ) ) { Fail( DrnStoreRefusal.Closed ); return true; }
		refusal = StoreCarTerms( caller, spawn, offer.Model, out var car, out var cost, out var seller );
		if ( refusal != DrnStoreRefusal.None ) { Fail( refusal ); return true; }
		var staffed = offer.Mode == DrnStoreMode.Staffed;
		if ( car.Base != offer.Base || cost != offer.Cost || spawn.Site.BusinessId != offer.BusinessId
			|| (staffed && seller.Id != offer.Seller) ) { Fail( DrnStoreRefusal.Changed ); return true; }

		// Business takes the money in one entry by the receipt. Only an exception (state unknown) is re-called with the same
		// receipt, which can't charge twice: Business resends its kept entry and the ledger answers None if it landed.
		var sale = StoreBusinessStaff.DirectSale;
		var receipt = Guid.NewGuid();
		var what = $"{offer.SiteId} {offer.Model}";
		var actor = staffed ? seller.SteamId.Value : caller.SteamId.Value;
		var siteKey = offer.Site;
		var buyerAccount = caller.SteamId.Value;
		var sellerAccount = staffed ? seller.SteamId.Value : 0L;
		Func<DrnStoreRefusal> pay = staffed
			? () => sale.StaffSale( offer.BusinessId, seller, caller, cost, receipt )
			: () => sale.NpcSale( offer.BusinessId, caller, car.Base, cost, receipt );
		var (paid, threw) = StoreCarPay( pay );
		if ( paid != DrnStoreRefusal.None )
		{
			if ( threw )
			{
				// The payment may have landed: keep re-calling by the same receipt until the ledger answers, then deliver.
				storeCarPayments.Add( new StoreCarPayment( pay, () => StoreCarPaid( siteKey, offer.Model, cost, receipt, buyerAccount, sellerAccount, actor, what ),
					receipt, cost, what ) { NextTry = RealTime.NowDouble + StoreCarGrantRetrySeconds } );
				Log.Warning( $"[drn.stores] car sale ${cost} for receipt {receipt:N} ({what}) has an unknown payment state; re-checking by receipt" );
			}
			Fail( paid is DrnStoreRefusal.Funds or DrnStoreRefusal.Unavailable ? paid : DrnStoreRefusal.Declined );
			return true;
		}
		StoreCarPaid( siteKey, offer.Model, cost, receipt, buyerAccount, sellerAccount, actor, what );
		Log.Info( $"[drn.stores] {caller.SteamId.Value} bought a {offer.Model} for ${cost} at {offer.SiteId} ({offer.Mode})" );
		SendStorePurchase( caller, code, true, DrnStoreRefusal.None, offer.Model );
		return true;
	}

	// One payment call plus one same-receipt re-call if it threw. Threw is true when any attempt threw.
	private static (DrnStoreRefusal Paid, bool Threw) StoreCarPay( Func<DrnStoreRefusal> pay )
	{
		var threw = false;
		for ( var attempt = 0; attempt < 2; attempt++ )
		{
			try { return (pay(), threw); }
			catch ( Exception error )
			{
				Log.Error( error );
				threw = true;
			}
		}
		return (DrnStoreRefusal.Unavailable, true);
	}

	// After the money is in: a staffed sale takes the car from stock, then the car goes to the buyer's garage by receipt.
	// Implemented by the activity log.
	static partial void LogCarSold( long buyer, long seller, string model, int cost );

	private void StoreCarPaid( Guid siteKey, string model, int cost, Guid receipt, long buyer, long seller, long actor, string what )
	{
		LogCarSold( buyer, seller, model, cost );
		if ( seller != 0 )
		{
			var stock = SpawnFor( siteKey )?.Stock?.Append( StoreStockKind.Sold, model, -1, cost, receipt, seller ) ?? StoreStockResult.Failed;
			if ( stock is not (StoreStockResult.Applied or StoreStockResult.Repeated) )
				Log.Warning( $"[drn.stores] stock for car receipt {receipt:N} ({what}) not taken: {stock}; reconcile the stock journal" );
			StoreRecordSale( seller );
		}
		var grant = new StoreCarGrant( buyer, model, receipt, actor, what );
		if ( !TryStoreCarGrant( grant ) ) storeCarGrants.Add( grant with { NextTry = RealTime.NowDouble + StoreCarGrantRetrySeconds } );
	}

	private sealed record StoreCarPayment( Func<DrnStoreRefusal> Pay, Action Paid, Guid Receipt, int Cost, string What )
	{
		internal int Tries { get; init; } = 1;
		internal double NextTry { get; init; }
	}
	private readonly List<StoreCarPayment> storeCarPayments = new();

	// Unknown payment states (car sales, and wholesale stock from StoreRestockCore): None → deliver; Unavailable or another exception → try again later; anything else → log.
	private void RetryStoreCarPayments()
	{
		var now = RealTime.NowDouble;
		for ( var i = storeCarPayments.Count - 1; i >= 0; i-- )
		{
			var payment = storeCarPayments[i];
			if ( now < payment.NextTry ) continue;
			var (paid, threw) = StoreCarPay( payment.Pay );
			if ( paid == DrnStoreRefusal.None )
			{
				storeCarPayments.RemoveAt( i );
				Log.Info( $"[drn.stores] payment for receipt {payment.Receipt:N} ({payment.What}) confirmed; delivering" );
				payment.Paid();
				continue;
			}
			if ( (paid != DrnStoreRefusal.Unavailable && !threw) || payment.Tries + 1 >= StoreCarGrantTries )
			{
				storeCarPayments.RemoveAt( i );
				Log.Warning( $"[drn.stores] payment ${payment.Cost} for receipt {payment.Receipt:N} ({payment.What}) unresolved: {paid}; reconcile the business journal" );
				continue;
			}
			storeCarPayments[i] = payment with { Tries = payment.Tries + 1, NextTry = now + StoreCarGrantRetrySeconds };
		}
	}

	// True when the car is in the garage (or nothing more can be done: logged for a manual refund).
	private static bool TryStoreCarGrant( StoreCarGrant grant )
	{
		OwnedVehicleResult result;
		try { result = GrantVehicle( grant.Account, grant.Model, grant.Receipt, grant.Actor, out _ ); }
		catch ( Exception error )
		{
			Log.Error( error );
			result = OwnedVehicleResult.Failed;
		}
		if ( result is OwnedVehicleResult.Refused or OwnedVehicleResult.Full )
			Log.Warning( $"[drn.stores] paid car for receipt {grant.Receipt:N} ({grant.What}, account {grant.Account}) not delivered: {result}; refund it from the business journal" );
		return result != OwnedVehicleResult.Failed;
	}

	private void RetryStoreCarGrants()
	{
		var now = RealTime.NowDouble;
		for ( var i = storeCarGrants.Count - 1; i >= 0; i-- )
		{
			var grant = storeCarGrants[i];
			if ( now < grant.NextTry ) continue;
			if ( TryStoreCarGrant( grant ) ) { storeCarGrants.RemoveAt( i ); continue; }
			if ( grant.Tries + 1 >= StoreCarGrantTries )
			{
				storeCarGrants.RemoveAt( i );
				Log.Warning( $"[drn.stores] paid car for receipt {grant.Receipt:N} ({grant.What}, account {grant.Account}) not delivered after "
					+ $"{StoreCarGrantTries} tries; grant it with the same receipt or refund it" );
				continue;
			}
			storeCarGrants[i] = grant with { Tries = grant.Tries + 1, NextTry = now + StoreCarGrantRetrySeconds };
		}
	}
}

// The car lot's sign: Assets' lot_sign at the lot centre, facing the street. A fixture, never a prop.
public sealed partial class GameManager
{
	private const string StoreLotSignModel = "models/drn/store/lot_sign.vmdl";

	private GameObject SpawnLotSign( StoreSiteSpec spec, StoreLotSpec lot )
	{
		try
		{
			var go = Scene.CreateObject( false );
			go.Name = $"drn_store_lot {spec.Id}";
			go.Tags.Add( StoreFixtureTag );
			go.Flags |= GameObjectFlags.NotSaved;
			go.WorldPosition = lot.Position;
			go.WorldRotation = Rotation.FromYaw( lot.Yaw );
			var model = Model.Load( StoreLotSignModel );
			if ( model is null || model.IsError ) model = Model.Load( DrnStoreSite.FallbackCounterModel );
			go.Components.Create<ModelRenderer>().Model = model;
			go.Components.Create<ModelCollider>().Model = model;
			go.Enabled = true;
			go.NetworkSpawn();
			return go;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] lot sign for {spec.Id} not spawned: {error.Message}" );
			return null;
		}
	}
}
