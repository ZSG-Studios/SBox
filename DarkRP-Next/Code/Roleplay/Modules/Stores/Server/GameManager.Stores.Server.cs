using DarkRPNext;

// Stores on the dedicated host: sites from darkrp/stores/<map>.json (StoreSites), the NPC handover per site
// (DrnStoreRules.Next with Business's owner and on-duty answers), and the NPC sale path. A sale reuses the shop's
// approved listing (base price and holding limit), prices it with the site's markup, settles it with the same
// profile journal call as the Shop (Accounts.TryPurchase, one row, cash first then bank) and then credits the
// markup with a distinct settlement receipt: to the city treasury in a city store, to the business account in an owned one.
// The base part is a wholesale sink. The actor is always Rpc.Caller's own ready session and live pawn.
public sealed partial class GameManager
{
	// Seller is the on-duty staff member's connection id for a staffed sale, Guid.Empty for the NPC.
	private sealed record StoreOffer( Guid Code, Guid Site, string SiteId, int Base, int Markup, int Cost,
		DrnStoreMode Mode, string BusinessId, Guid Seller = default );

	private sealed class StoreSpawn
	{
		internal StoreSiteSpec Spec;
		internal DrnStoreSite Site;
		internal GameObject Clerk;
		internal double NextBusinessTry;
		internal StoreStock Stock;
		internal double NextStockTry;
		internal readonly List<DrnStoreShelf> Shelves = new();
		internal double NextShelfLabel;
		internal GameObject LotSign;
		internal GameObject LotBollards;
		internal readonly List<GameObject> LotCars = new();
		internal string LotShown;
	}

	private readonly PurchaseQuotes storeQuotes = new();
	private readonly Dictionary<Guid, StoreOffer> storeOffers = new();
	private readonly Dictionary<Guid, double> storeNextRequest = new();
	private readonly List<StoreSpawn> storeSpawns = new();
	private StoreMapConfig storeConfig;
	// Fixture tag for Safeguard when mounted.
	private const string StoreFixtureTag = "drn_fixture";
	private string storeMap;
	private bool storeReload = true;
	private RealTimeSince sinceStoreTick;

	// ---------------------------------------------------------------- actor and site checks

	private DrnStoreRefusal StoreActor( Connection caller, out Player pawn, out Profile profile, out RpSettings settings )
	{
		pawn = null;
		profile = null;
		settings = null;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !OwnsActiveScene()
			|| storeConfig is not { Enabled: true } ) return DrnStoreRefusal.Unavailable;
		var now = RealTime.NowDouble;
		if ( storeNextRequest.TryGetValue( caller.Id, out var next ) && now < next ) return DrnStoreRefusal.Busy;
		storeNextRequest[caller.Id] = now + DrnStoreRules.RequestInterval;
		if ( !IsActiveBuyer( caller ) ) return DrnStoreRefusal.Unavailable;
		settings = RpConfig.EnsureLoaded() ? RpConfig.Current : null;
		if ( settings is null || !settings.Enabled( "Characters" ) || !settings.Enabled( "Economy" )
			|| !settings.Enabled( "Commerce" ) || !settings.Enabled( "Inventory" ) ) return DrnStoreRefusal.Unavailable;
		profile = Accounts.Get( caller.Id );
		if ( profile is null ) return DrnStoreRefusal.Unavailable;
		pawn = FindLivePlayer( caller );
		if ( !pawn.IsValid() || pawn.Scene != Scene || pawn.Health <= 0 || !ReferenceEquals( pawn.Network.Owner, caller ) )
			return DrnStoreRefusal.NotAlive;
		return DrnStoreRefusal.None;
	}

	private StoreSpawn SpawnFor( Guid siteKey ) =>
		storeSpawns.FirstOrDefault( x => x.Site.IsValid() && x.Site.SiteKey == siteKey && x.Site.Scene == Scene );

	// Range from the eye to the counter or one of the store's shelves, and nothing solid between them except that
	// counter or shelf, or the clerk.
	private StoreSpawn NearStore( Player pawn, Guid siteKey )
	{
		var spawn = SpawnFor( siteKey );
		if ( spawn is null || !pawn.IsValid() ) return null;
		if ( Reaches( pawn, spawn, spawn.Site.GameObject, 40f ) ) return spawn;
		foreach ( var shelf in spawn.Shelves )
			if ( shelf.IsValid() && Reaches( pawn, spawn, shelf.GameObject, 40f ) ) return spawn;
		return null;
	}

	private bool Reaches( Player pawn, StoreSpawn spawn, GameObject target, float height )
	{
		var eye = pawn.EyeTransform.Position;
		var at = target.WorldPosition + Vector3.Up * height;
		var distance = eye.Distance( at );
		if ( !(distance <= DrnStoreRules.UseDistance) ) return false;
		var hit = Scene.Trace.Ray( eye, at ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !hit.Hit || hit.Distance >= distance - 8f ) return true;
		var go = hit.GameObject;
		return go.IsValid() && (go == target || go.IsAncestor( target )
			|| (spawn.Clerk.IsValid() && (go == spawn.Clerk || go.IsAncestor( spawn.Clerk ))));
	}

	private void SendStoreRefusal( Connection caller, Guid request, DrnStoreRefusal refusal )
	{
		if ( refusal == DrnStoreRefusal.Busy || request == Guid.Empty || caller is null || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) ) ReceiveStoreRefusal( caller.Id, request, (byte)refusal );
	}

	private void SendStorePurchase( Connection caller, Guid code, bool bought, DrnStoreRefusal refusal, string productId )
	{
		if ( caller is null || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) ) ReceiveStorePurchase( caller.Id, code, bought, (byte)refusal, productId ?? "" );
	}

	// ---------------------------------------------------------------- catalogue

	private (ProductDefinition Product, ShopPrice Price)? StoreListing( ShopStartup shop, StoreSiteSpec spec, string id )
	{
		if ( shop is null || !shop.TryGet( id, out var product, out var price ) || product.Id != id
			|| price.StockLimit <= 0 || price.Cost <= 0 || storeConfig?.Disabled( id ) == true ) return null;
		if ( spec.Products is { Count: > 0 } ) return spec.Products.Contains( id ) ? (product, price) : null;
		var category = DrnItems.Resolve( id, DrnConsumables.TryGet( id, out _ ) ).Category;
		return DrnStoreRules.Categories( spec.Kind ).Contains( category ) ? (product, price) : null;
	}

	// A car store sells priced car models (store file CarPrices, or the site's exact Products list among them).
	private (OwnedVehicleModel Model, int Base)? StoreCar( StoreSpawn spawn, string id )
	{
		if ( spawn.Spec.Kind != DrnStoreKind.Car || storeConfig is null || OwnedVehicleModels.Find( id ) is not { } model
			|| storeConfig.Disabled( id ) || VehicleSwitchedOff( id ) || !storeConfig.Cars.TryGetValue( id, out var price ) || price <= 0 ) return null;
		return spawn.Spec.Products is { Count: > 0 } list && !list.Contains( id ) ? null : (model, price);
	}

	private IEnumerable<string> StoreCarIds( StoreSpawn spawn ) =>
		storeConfig is null ? Enumerable.Empty<string>()
			: storeConfig.Cars.Keys.OrderBy( x => x, StringComparer.Ordinal ).Where( id => StoreCar( spawn, id ) is not null );

	/// <summary>Name and base price of something this store sells: a Shop product, or a car in a car store.</summary>
	private (string Name, int Base)? StoreItem( ShopStartup shop, StoreSpawn spawn, string id )
	{
		if ( spawn.Spec.Kind == DrnStoreKind.Car ) return StoreCar( spawn, id ) is { } car ? (car.Model.Name, car.Base) : null;
		return StoreListing( shop, spawn.Spec, id ) is { } listing ? (listing.Product.DisplayName, listing.Price.Cost) : null;
	}

	private static bool StoreSells( DrnStoreMode mode ) => DrnStoreRules.NpcSells( mode ) || mode == DrnStoreMode.Staffed;

	/// <summary>Staff price bounds for a base price: [base, base + StaffMaxMarkup%].</summary>
	private int? StaffPriceCeiling( int baseCost ) => DrnStoreRules.Price( baseCost, storeConfig?.StaffMaxMarkup ?? DrnStoreRules.DefaultStaffMaxMarkup );

	/// <summary>What one unit costs here now: the NPC price, or for a staffed store the staff price (default: the owner's
	/// markup) while the store has the product in stock. Null when it doesn't sell it now.</summary>
	private int? StoreSellPrice( StoreSpawn spawn, int baseCost, string id )
	{
		var site = spawn.Site;
		if ( DrnStoreRules.NpcSells( site.Mode ) ) return DrnStoreRules.Price( baseCost, site.Markup );
		if ( site.Mode != DrnStoreMode.Staffed || spawn.Stock is not { Ready: true } stock || stock.Units( id ) <= 0 ) return null;
		var ceiling = StaffPriceCeiling( baseCost );
		var price = stock.StaffPrice( id ) ?? DrnStoreRules.Price( baseCost, site.Markup );
		return price is int p && ceiling is int max && p >= baseCost ? Math.Min( p, max ) : null;
	}

	/// <summary>The on-duty staff member who serves a customer at this counter: allowed to sell now, alive, near the
	/// counter, not the buyer; the nearest one earns the cut.</summary>
	private Connection StoreSeller( StoreSpawn spawn, Connection buyer )
	{
		var staff = StoreBusinessStaff.Current;
		var id = spawn.Site.BusinessId;
		if ( staff is null || id is null ) return null;
		Connection best = null;
		var bestDistance = float.MaxValue;
		foreach ( var c in Connection.All )
		{
			if ( c is null || ReferenceEquals( c, buyer ) || !ProfileReady( c ) ) continue;
			var pawn = FindLivePlayer( c );
			if ( !pawn.IsValid() || pawn.Health <= 0 ) continue;
			var d = pawn.WorldPosition.Distance( spawn.Site.WorldPosition );
			if ( d > DrnStoreRules.StaffServeDistance || d >= bestDistance ) continue;
			bool can;
			try { can = staff.CanSell( id, c ); }
			catch ( Exception ) { can = false; }
			if ( can ) (best, bestDistance) = (c, d);
		}
		return best;
	}

	private List<DrnStoreRow> StoreRows( StoreSpawn spawn, Profile buyer )
	{
		var rows = new List<DrnStoreRow>();
		var shop = ShopStartup.Get( Scene );
		if ( shop is null || !StoreSells( spawn.Site.Mode ) ) return rows;
		ProductCatalog products;
		checkingPurchase = true;
		try { if ( !shop.TryGetApprovedProducts( out products ) ) return rows; }
		finally { checkingPurchase = false; }
		var staffed = spawn.Site.Mode == DrnStoreMode.Staffed;
		IEnumerable<string> ids = staffed ? spawn.Stock?.Stocked ?? Enumerable.Empty<string>()
			: spawn.Spec.Products is { Count: > 0 } list ? list : products.Products.Select( x => x.Id );
		foreach ( var id in ids )
		{
			if ( StoreListing( shop, spawn.Spec, id ) is not { } listing ) continue;
			if ( StoreSellPrice( spawn, listing.Price.Cost, id ) is not int cost ) continue;
			rows.Add( new DrnStoreRow( id, listing.Product.DisplayName, cost, listing.Price.StockLimit,
				Math.Max( 0, buyer?.Inventory.GetValueOrDefault( id ) ?? 0 ), staffed ? spawn.Stock.Units( id ) : -1 ) );
			if ( rows.Count == DrnStoreRules.MaxRows ) break;
		}
		return rows;
	}

	// ---------------------------------------------------------------- requests

	private void OpenStoreOnHost( Connection caller, Guid siteKey )
	{
		var refusal = StoreActor( caller, out var pawn, out var profile, out _ );
		var spawn = refusal == DrnStoreRefusal.None ? NearStore( pawn, siteKey ) : null;
		if ( refusal == DrnStoreRefusal.None && spawn is null ) refusal = DrnStoreRefusal.TooFar;
		if ( refusal != DrnStoreRefusal.None )
		{
			SendStoreRefusal( caller, siteKey, refusal );
			return;
		}
		var site = spawn.Site;
		var rows = spawn.Spec.Kind == DrnStoreKind.Car ? StoreCarRows( spawn, caller ) : StoreRows( spawn, profile );
		using ( Rpc.FilterInclude( caller ) )
			ReceiveStoreOpened( caller.Id, siteKey, site.DisplayTitle, (byte)site.Kind, (byte)site.Mode, site.Markup, DrnStoreRules.Pack( rows ) );
	}

	private void StoreQuoteOnHost( Connection caller, Guid siteKey, string productId, Guid request )
	{
		var refusal = StoreActor( caller, out var pawn, out var profile, out var settings );
		var spawn = refusal == DrnStoreRefusal.None ? NearStore( pawn, siteKey ) : null;
		Connection tradeSeller = null;
		if ( refusal == DrnStoreRefusal.None && spawn is null ) spawn = TradeStore( caller, pawn, siteKey, productId, out tradeSeller );
		if ( refusal == DrnStoreRefusal.None && spawn is null ) refusal = DrnStoreRefusal.TooFar;
		if ( refusal == DrnStoreRefusal.None && !StoreSells( spawn.Site.Mode ) ) refusal = DrnStoreRefusal.Closed;
		if ( refusal == DrnStoreRefusal.None && spawn.Spec.Kind == DrnStoreKind.Car )
		{
			storeQuotes.Cancel( caller.Id );
			storeOffers.Remove( caller.Id );
			StoreCarQuoteOnHost( caller, spawn, productId, request );
			return;
		}
		storeCarOffers.Remove( caller.Id );
		var shop = ShopStartup.Get( Scene );
		var listing = refusal == DrnStoreRefusal.None ? StoreListing( shop, spawn.Spec, productId ) : null;
		if ( refusal == DrnStoreRefusal.None && listing is null ) refusal = DrnStoreRefusal.NotListed;
		if ( refusal == DrnStoreRefusal.None && StoreNeedsPermit( spawn, caller ) ) refusal = DrnStoreRefusal.NoPermit;
		var site = spawn?.Site;
		var staffed = site?.Mode == DrnStoreMode.Staffed;
		var seller = refusal == DrnStoreRefusal.None && staffed ? tradeSeller ?? StoreSeller( spawn, caller ) : null;
		if ( refusal == DrnStoreRefusal.None && staffed && seller is null ) refusal = DrnStoreRefusal.NoStaff;
		var cost = refusal == DrnStoreRefusal.None ? StoreSellPrice( spawn, listing.Value.Price.Cost, productId ) : null;
		if ( refusal == DrnStoreRefusal.None && cost is null ) refusal = staffed ? DrnStoreRefusal.OutOfStock : DrnStoreRefusal.NotListed;
		storeQuotes.Cancel( caller.Id );
		storeOffers.Remove( caller.Id );
		if ( refusal != DrnStoreRefusal.None )
		{
			SendStoreRefusal( caller, request, refusal );
			return;
		}

		var product = listing.Value.Product;
		var terms = new ShopPrice( cost.Value, listing.Value.Price.StockLimit );
		var quote = storeQuotes.Issue( caller.Id, profile, product, terms, settings, RealTime.NowDouble, shop.ApprovalIdentity( product.Id ) );
		if ( quote is null )
		{
			SendStoreRefusal( caller, request, PurchaseQuotes.CapacityRefusal( profile, settings, product.Id ) is not null
				? DrnStoreRefusal.Capacity : DrnStoreRefusal.Funds );
			return;
		}
		storeOffers[caller.Id] = new StoreOffer( quote.Code, siteKey, spawn.Spec.Id, listing.Value.Price.Cost, site.Markup, cost.Value,
			site.Mode, site.BusinessId, seller?.Id ?? Guid.Empty );
		using ( Rpc.FilterInclude( caller ) ) ReceiveStoreReview( caller.Id, request, product.Id, cost.Value, quote.Code );
	}

	private void StoreCancelOnHost( Connection caller, Guid code )
	{
		if ( caller is not null && storeCarOffers.TryGetValue( caller.Id, out var car ) && car.Code == code ) storeCarOffers.Remove( caller.Id );
		if ( caller is null || !storeOffers.TryGetValue( caller.Id, out var offer ) || offer.Code != code ) return;
		storeOffers.Remove( caller.Id );
		storeQuotes.Cancel( caller.Id );
	}

	private void StoreConfirmOnHost( Connection caller, Guid code )
	{
		if ( StoreCarConfirmOnHost( caller, code ) ) return;
		// A confirmation is paced like any request but is never dropped silently: the screen waits for an answer.
		var refusal = StoreActor( caller, out var pawn, out var profile, out var settings );
		if ( refusal == DrnStoreRefusal.Busy ) storeNextRequest.Remove( caller.Id );
		if ( refusal == DrnStoreRefusal.Busy ) refusal = StoreActor( caller, out pawn, out profile, out settings );
		if ( caller is null || !storeOffers.TryGetValue( caller.Id, out var offer ) || offer.Code != code )
		{
			SendStorePurchase( caller, code, false, refusal == DrnStoreRefusal.None ? DrnStoreRefusal.QuoteExpired : refusal, "" );
			return;
		}
		storeOffers.Remove( caller.Id );
		var quote = storeQuotes.Take( caller.Id, code.ToString( "N" ), RealTime.NowDouble );
		var id = quote?.Product.Id ?? "";
		void Fail( DrnStoreRefusal why ) => SendStorePurchase( caller, code, false, why, id );
		if ( refusal != DrnStoreRefusal.None ) { Fail( refusal ); return; }
		if ( quote is null ) { Fail( DrnStoreRefusal.QuoteExpired ); return; }
		if ( !ReferenceEquals( profile, quote.Buyer ) || !ReferenceEquals( settings, quote.Settings ) ) { Fail( DrnStoreRefusal.Changed ); return; }

		// The site, its mode, price and seller and the shop's approved listing must be exactly what was quoted.
		Connection tradeSeller = null;
		var spawn = NearStore( pawn, offer.Site ) ?? TradeStore( caller, pawn, offer.Site, id, out tradeSeller );
		if ( spawn is null ) { Fail( DrnStoreRefusal.TooFar ); return; }
		var site = spawn.Site;
		if ( !StoreSells( site.Mode ) || site.Mode != offer.Mode ) { Fail( DrnStoreRefusal.Closed ); return; }
		if ( StoreNeedsPermit( spawn, caller ) ) { Fail( DrnStoreRefusal.NoPermit ); return; }
		var staffed = offer.Mode == DrnStoreMode.Staffed;
		var staff = StoreBusinessStaff.Current;
		Connection seller = null;
		if ( staffed )
		{
			seller = Connection.Find( offer.Seller );
			if ( seller is null || staff is null || !ReferenceEquals( tradeSeller ?? StoreSeller( spawn, caller ), seller ) ) { Fail( DrnStoreRefusal.NoStaff ); return; }
		}
		var shop = ShopStartup.Get( Scene );
		bool StillListed() => shop is not null && ReferenceEquals( shop, ShopStartup.Get( Scene ) )
			&& ReferenceEquals( quote.Approval, shop.ApprovalIdentity( id ) )
			&& ReferenceEquals( quote.Registration, CompiledProducts.Find( id ) )
			&& StoreListing( shop, spawn.Spec, id ) is { } now && now.Product == quote.Product && now.Price.Cost == offer.Base
			&& site.Mode == offer.Mode && site.BusinessId == offer.BusinessId
			&& StoreSellPrice( spawn, offer.Base, id ) == offer.Cost && quote.Price.Cost == offer.Cost;
		if ( !StillListed() ) { Fail( staffed && spawn.Stock?.Units( id ) <= 0 ? DrnStoreRefusal.OutOfStock : DrnStoreRefusal.Changed ); return; }

		var held = quote.Buyer.Inventory.GetValueOrDefault( id );
		bool allowed;
		checkingPurchase = true;
		try { allowed = PurchaseAdmissionRules.CanBuy( Scene, caller, id, offer.Cost, held ); }
		finally { checkingPurchase = false; }
		// An addon callback can replace the profile, settings or listing.
		if ( !IsActiveBuyer( caller ) ) return;
		if ( !allowed ) { Fail( DrnStoreRefusal.Declined ); return; }
		if ( !ReferenceEquals( Accounts.Get( caller.Id ), quote.Buyer ) || !ReferenceEquals( RpConfig.Current, quote.Settings )
			|| !StillListed() || quote.Buyer.Inventory.GetValueOrDefault( id ) != held ) { Fail( DrnStoreRefusal.Changed ); return; }
		if ( PurchaseLimitReason( quote.Buyer, settings, id, offer.Cost ) is not null )
		{
			Fail( PurchaseQuotes.CapacityRefusal( quote.Buyer, settings, id ) is not null ? DrnStoreRefusal.Capacity : DrnStoreRefusal.Funds );
			return;
		}

		bool purchased;
		try { purchased = Accounts.TryPurchase( caller.Id, id, offer.Cost, PurchaseQuotes.StackLimit( quote.Price, settings ), quote.Receipt ); }
		catch ( Exception error )
		{
			// A complete row may exist despite a failed acknowledgement: reload the profile, credit nothing.
			Log.Error( error );
			ProfileUnavailable( caller );
			return;
		}
		if ( !purchased ) { Fail( DrnStoreRefusal.Declined ); return; }

		var committed = Accounts.Get( caller.Id );
		if ( committed is null || committed.Account != quote.Buyer.Account || committed.Receipt != quote.Receipt
			|| committed.Inventory.GetValueOrDefault( id ) != held + 1 ) return;
		checkingPurchase = true;
		try { PurchaseEvents.Publish( Scene, new( committed.Account, committed.Receipt, id, offer.Cost, committed.Inventory[id] ) ); }
		finally { checkingPurchase = false; }
		if ( staffed )
		{
			PayStaffedSale( spawn, offer, seller, quote.Receipt, id );
			StoreRecordSale( seller.SteamId.Value );
		}
		else PayStoreMarkup( offer, quote.Receipt, id );
		Log.Info( $"[drn.stores] {caller.SteamId.Value} bought 1 × {id} for ${offer.Cost} at {offer.SiteId} ({offer.Mode}"
			+ (staffed ? $", sold by {seller.SteamId.Value})" : $", +{offer.Markup}%)") );
		if ( tradeSeller is not null ) storeTrades.Remove( caller.Id );
		SendStorePurchase( caller, code, true, DrnStoreRefusal.None, id );
	}

	// PurchaseQuotes issues v4 GUIDs. Flip the version nibble to v8 for the separate business
	// entry. This preserves every random bit and applying the same mask recovers the purchase.
	private static Guid StoreSettlementReceipt( Guid purchase )
	{
		var bytes = purchase.ToByteArray();
		bytes[7] ^= 0xC0;
		return new Guid( bytes );
	}

	// Stock follows the purchase. Assign the business receipt once, before the first attempt,
	// so retries keep the original credit identity even when the seller leaves.
	private void PayStaffedSale( StoreSpawn spawn, StoreOffer offer, Connection seller, Guid receipt, string productId )
	{
		var stock = spawn.Stock?.Append( StoreStockKind.Sold, productId, -1, offer.Cost, receipt, seller.SteamId.Value )
			?? StoreStockResult.Failed;
		if ( stock is not (StoreStockResult.Applied or StoreStockResult.Repeated) )
			Log.Warning( $"[drn.stores] stock for receipt {receipt:N} ({offer.SiteId} {productId}) not taken: {stock}; reconcile the stock journal" );
		var credit = new StoreCredit( offer.BusinessId, seller.Id, offer.Cost, StoreSettlementReceipt( receipt ),
			$"{offer.SiteId} {productId}, purchase {receipt:N}" );
		if ( TryStoreCredit( credit, seller ) == StoreCreditResult.Retry )
			storeCredits.Add( credit with { NextTry = RealTime.NowDouble + StoreCreditRetrySeconds } );
	}

	private const double StoreCreditRetrySeconds = 10;
	private const int StoreCreditTries = 30;
	private sealed record StoreCredit( string BusinessId, Guid Seller, int Amount, Guid Receipt, string What )
	{
		internal int Tries { get; init; } = 1;
		internal double NextTry { get; init; }
	}
	private readonly List<StoreCredit> storeCredits = new();

	// NPC markup the buyer paid but Business couldn't credit yet, retried by the same settlement receipt.
	private readonly List<StoreCredit> storeMarkups = new();

	private void RetryStoreMarkups()
	{
		var now = RealTime.NowDouble;
		for ( var i = storeMarkups.Count - 1; i >= 0; i-- )
		{
			var credit = storeMarkups[i];
			if ( now < credit.NextTry ) continue;
			bool paid;
			try { paid = StoreBusiness.Current.CreditMarkup( credit.BusinessId, credit.Amount, credit.Receipt ); }
			catch ( Exception error )
			{
				Log.Error( error );
				paid = false;
			}
			if ( !paid && credit.Tries + 1 < StoreCreditTries )
			{
				storeMarkups[i] = credit with { Tries = credit.Tries + 1, NextTry = now + StoreCreditRetrySeconds };
				continue;
			}
			storeMarkups.RemoveAt( i );
			if ( !paid ) Log.Warning( $"[drn.stores] markup ${credit.Amount}, settlement {credit.Receipt:N} ({credit.What}) not credited after "
				+ $"{StoreCreditTries} tries; reconcile from the buyer's journal" );
		}
	}

	// Credited, Retry (business side unavailable, or an exception: the row may or may not exist, and a retry by the same
	// receipt can't pay twice) or Refused (stop: logged for reconciliation).
	private static StoreCreditResult TryStoreCredit( StoreCredit credit, Connection seller )
	{
		StoreCreditResult result;
		try { result = StoreBusinessStaff.Current?.CreditSaleOnce( credit.BusinessId, seller, credit.Amount, credit.Receipt ) ?? StoreCreditResult.Retry; }
		catch ( Exception error )
		{
			Log.Error( error );
			result = StoreCreditResult.Retry;
		}
		if ( result == StoreCreditResult.Refused )
			Log.Warning( $"[drn.stores] staffed sale ${credit.Amount} for receipt {credit.Receipt:N} ({credit.What}) refused by Business; "
				+ "an earlier attempt may have landed: reconcile from the buyer's journal" );
		return result;
	}

	// Retries keep going after the seller leaves (credited without a cut, as Business does) until Credited or Refused.
	private void RetryStoreCredits()
	{
		var now = RealTime.NowDouble;
		for ( var i = storeCredits.Count - 1; i >= 0; i-- )
		{
			var credit = storeCredits[i];
			if ( now < credit.NextTry ) continue;
			if ( TryStoreCredit( credit, Connection.Find( credit.Seller ) ) != StoreCreditResult.Retry ) { storeCredits.RemoveAt( i ); continue; }
			if ( credit.Tries + 1 >= StoreCreditTries )
			{
				storeCredits.RemoveAt( i );
				Log.Warning( $"[drn.stores] staffed sale ${credit.Amount} for receipt {credit.Receipt:N} ({credit.What}) not credited after "
					+ $"{StoreCreditTries} tries; reconcile from the buyer's journal" );
				continue;
			}
			storeCredits[i] = credit with { Tries = credit.Tries + 1, NextTry = now + StoreCreditRetrySeconds };
		}
	}

	// Keep both identities available for reconciliation if the markup credit fails.
	private static void PayStoreMarkup( StoreOffer offer, Guid receipt, string productId )
	{
		var share = DrnStoreRules.MarkupShare( offer.Base, offer.Markup );
		if ( share <= 0 ) return;
		var business = StoreBusiness.Current;
		var reason = $"store {offer.SiteId} {productId}";
		bool paid;
		// Business routes it: the business account when owned, the treasury when city-owned (or with no business id).
		var settlement = StoreSettlementReceipt( receipt );
		try { paid = business.CreditMarkup( offer.BusinessId, share, settlement ); }
		catch ( Exception error )
		{
			Log.Error( error );
			paid = false;
		}
		if ( paid || ReferenceEquals( business, StoreBusiness.NoBusiness ) || Current is not { } manager ) return;
		Log.Warning( $"[drn.stores] markup ${share} for purchase {receipt:N}, settlement {settlement:N} ({reason}) not credited yet; retrying" );
		manager.storeMarkups.Add( new StoreCredit( offer.BusinessId, Guid.Empty, (int)share, settlement, $"{reason}, purchase {receipt:N}" )
			{ NextTry = RealTime.NowDouble + StoreCreditRetrySeconds } );
	}

	// ---------------------------------------------------------------- sites, clerks and handover

	/// <summary>Host, every frame: load the map's store file, keep one site per spec, run the NPC handover.</summary>
	internal void AdvanceStores()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || sinceStoreTick < 0.25f ) return;
		sinceStoreTick = 0;
		if ( storeCredits.Count > 0 ) RetryStoreCredits();
		if ( storeMarkups.Count > 0 ) RetryStoreMarkups();
		if ( storeCarGrants.Count > 0 ) RetryStoreCarGrants();
		if ( storeCarPayments.Count > 0 ) RetryStoreCarPayments();
		if ( storeLeaving.Count > 0 ) AdvanceLeavingClerks();
		WatchStoreAddonSites();
		AdvanceStoreShipments();
		AdvanceStoreLots();
		var map = StoreMapId();
		if ( map != storeMap || storeReload )
		{
			storeReload = false;
			storeMap = map;
			string error = null;
			var loaded = map is null ? null : StoreSites.Load( map, out error );
			if ( map is not null && loaded is null )
				Log.Warning( $"[drn.stores] {StoreSites.PathFor( map )} not used: {error}. Keeping the previous store config." );
			storeConfig = loaded is null ? (map is null ? null : storeConfig ?? WithStoreShelves( map, StoreSites.Default( map ) ))
				: WithStoreShelves( map, loaded );
			ClearStores();
		}
		foreach ( var id in storeNextRequest.Keys.Where( id => !sessions.ContainsKey( id ) ).ToArray() )
		{
			storeNextRequest.Remove( id );
			storeOffers.Remove( id );
			storeCarOffers.Remove( id );
			storeTrades.Remove( id );
			storeQuotes.Cancel( id );
		}
		if ( storeConfig is not { Enabled: true } ) { ClearStores(); return; }
		if ( storeSpawns.Count == 0 && ActiveStoreSites().Any() ) SpawnStores();
		foreach ( var spawn in storeSpawns ) Handover( spawn );
	}

	private string StoreMapId()
	{
		MapInstance launch = null;
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || !map.Active || !map.UseMapFromLaunch ) continue;
			if ( launch is not null || !map.IsLoaded ) return null;
			launch = map;
		}
		var id = launch is null ? "" : RpConfig.NormalizeMapId( launch.MapName );
		return string.IsNullOrEmpty( id ) ? null : id;
	}

	private void ClearStores()
	{
		foreach ( var spawn in storeSpawns )
		{
			if ( spawn.Clerk.IsValid() ) spawn.Clerk.Destroy();
			foreach ( var shelf in spawn.Shelves ) if ( shelf.IsValid() ) shelf.GameObject.Destroy();
			if ( spawn.LotSign.IsValid() ) spawn.LotSign.Destroy();
			if ( spawn.LotBollards.IsValid() ) spawn.LotBollards.Destroy();
			ClearStoreLotCars( spawn );
			if ( spawn.Site.IsValid() ) spawn.Site.GameObject.Destroy();
		}
		storeSpawns.Clear();
		storeOffers.Clear();
		storeCarOffers.Clear();
		storeTrades.Clear();
		foreach ( var leaving in storeLeaving ) if ( leaving.Npc.IsValid() ) leaving.Npc.Destroy();
		storeLeaving.Clear();
		foreach ( var id in sessions.Keys ) storeQuotes.Cancel( id );
	}

	private void SpawnStores()
	{
		foreach ( var spec in ActiveStoreSites() )
		{
			var go = Scene.CreateObject( false );
			go.Name = $"drn_store {spec.Id}";
			go.Tags.Add( StoreFixtureTag );
			go.Flags |= GameObjectFlags.NotSaved;
			go.WorldPosition = spec.Position;
			go.WorldRotation = Rotation.FromYaw( spec.Yaw );
			var model = Model.Load( string.IsNullOrEmpty( storeConfig.CounterModel ) ? DrnStoreSite.DefaultCounterModel : storeConfig.CounterModel );
			if ( model is null || model.IsError ) model = Model.Load( DrnStoreSite.FallbackCounterModel );
			// MapCounter: the map has its own counter here, so ours is only the invisible collider players Use.
			if ( !spec.MapCounter ) go.Components.Create<ModelRenderer>().Model = model;
			go.Components.Create<ModelCollider>().Model = model;
			var site = go.Components.Create<DrnStoreSite>();
			site.SiteId = spec.Id;
			site.Kind = spec.Kind;
			site.Title = spec.Title;
			site.Mode = DrnStoreMode.City;
			site.Markup = DrnStoreRules.CityMarkup;
			site.Spawned = true;
			site.TradeDistance = storeConfig.TradeDistance;
			site.TradeSeconds = storeConfig.TradeSeconds;
			go.Components.Create<DrnStoreUse>().Site = go.Id;
			go.Enabled = true;
			go.NetworkSpawn();
			var spawn = new StoreSpawn { Spec = spec, Site = site };
			foreach ( var shelf in spec.Shelves ?? Array.Empty<StoreShelfSpec>() )
				if ( SpawnShelf( spawn, shelf ) is { } placed ) spawn.Shelves.Add( placed );
			if ( spec.Lot is { } lot )
			{
				spawn.LotSign = SpawnLotSign( spec, lot );
				spawn.LotBollards = SpawnStoreLotBollards( spec, lot );
			}
			storeSpawns.Add( spawn );
		}
		Log.Info( $"[drn.stores] {storeSpawns.Count} stores placed on {storeMap}" );
	}

	private void Handover( StoreSpawn spawn )
	{
		var site = spawn.Site;
		if ( !site.IsValid() ) return;
		var business = StoreBusiness.Current;
		var now = RealTime.NowDouble;
		// The staffed stock journal is replayed once; a store whose journal can't be read sells only through its NPC.
		if ( spawn.Stock is not { Ready: true } && now >= spawn.NextStockTry )
		{
			spawn.NextStockTry = now + 30;
			var stock = spawn.Stock ?? new StoreStock( spawn.Spec.Id );
			try
			{
				if ( !stock.Load( out var why ) ) Log.Warning( $"[drn.stores] stock for {spawn.Spec.Id} not loaded: {why}" );
			}
			catch ( Exception error )
			{
				Log.Warning( $"[drn.stores] stock for {spawn.Spec.Id} not loaded: {error.Message}" );
			}
			spawn.Stock = stock;
		}
		try
		{
			if ( site.BusinessId is null && now >= spawn.NextBusinessTry )
			{
				spawn.NextBusinessTry = now + 10;
				site.BusinessId = business.Register( spawn.Spec.Id, spawn.Spec.Kind, site.DisplayTitle,
					string.IsNullOrEmpty( spawn.Spec.Group ) ? null : spawn.Spec.Group, spawn.Spec.Position );
			}
			var id = site.BusinessId;
			var owned = id is not null && business.Owned( id );
			var markup = owned ? DrnStoreRules.ClampMarkup( business.Markup( id ) ) : DrnStoreRules.CityMarkup;
			// Business decides who serves (its on-duty list and grace period). Without an answer, the NPC sells.
			var (mode, ends) = (id is null ? null : business.Staffing( id )) is { } decided
				? (decided, 0d)
				: DrnStoreRules.Next( site.Mode, site.GraceEnds, owned, 0, now, storeConfig.GraceSeconds );
			if ( mode != site.Mode ) Log.Info( $"[drn.stores] {spawn.Spec.Id}: {site.Mode} -> {mode}" );
			site.Mode = mode;
			site.GraceEnds = ends;
			site.Markup = DrnStoreRules.NpcMarkup( mode, markup ) ?? markup;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] handover for {spawn.Spec.Id} skipped: {error.Message}" );
		}

		// The clerk stands behind the counter facing customers while the NPC sells, and leaves otherwise.
		var wantClerk = DrnStoreRules.NpcSells( site.Mode ) && !string.IsNullOrEmpty( storeConfig.ClerkPrefab );
		if ( !wantClerk && spawn.Clerk.IsValid() ) { StoreClerkLeave( spawn ); spawn.Clerk = null; }
		if ( wantClerk && !spawn.Clerk.IsValid() ) spawn.Clerk = SpawnClerk( spawn );
		if ( spawn.Shelves.Count > 0 && now >= spawn.NextShelfLabel )
		{
			spawn.NextShelfLabel = now + 1;
			LabelShelves( spawn );
		}
	}

	private DrnStoreShelf SpawnShelf( StoreSpawn spawn, StoreShelfSpec spec )
	{
		try
		{
			var go = Scene.CreateObject( false );
			go.Name = $"drn_store_shelf {spawn.Spec.Id} {spec.Product}";
			go.Tags.Add( StoreFixtureTag );
			go.Flags |= GameObjectFlags.NotSaved;
			go.WorldPosition = spec.Position;
			go.WorldRotation = Rotation.FromYaw( spec.Yaw );
			var model = Model.Load( DrnStoreShelf.DefaultModel );
			if ( model is null || model.IsError ) model = Model.Load( DrnStoreSite.FallbackCounterModel );
			go.Components.Create<ModelRenderer>().Model = model;
			go.Components.Create<ModelCollider>().Model = model;
			var shelf = go.Components.Create<DrnStoreShelf>();
			shelf.Site = spawn.Site.SiteKey;
			shelf.ProductId = spec.Product;
			shelf.ProductName = spec.Product;
			shelf.Price = 0;
			shelf.Stock = -1;
			go.Enabled = true;
			go.NetworkSpawn();
			return shelf;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] shelf {spec.Product} for {spawn.Spec.Id} not spawned: {error.Message}" );
			return null;
		}
	}

	// The prompt labels: the name and the price one unit costs now, with units left in a staffed store.
	private void LabelShelves( StoreSpawn spawn )
	{
		var shop = ShopStartup.Get( Scene );
		var staffed = spawn.Site.Mode == DrnStoreMode.Staffed;
		foreach ( var shelf in spawn.Shelves )
		{
			if ( !shelf.IsValid() ) continue;
			var item = StoreItem( shop, spawn, shelf.ProductId );
			var name = item?.Name is { Length: > 0 } n ? n : shelf.ProductId;
			var price = item is { } i ? StoreSellPrice( spawn, i.Base, shelf.ProductId ) ?? 0 : 0;
			var stock = staffed ? spawn.Stock is { Ready: true } s ? s.Units( shelf.ProductId ) : 0 : -1;
			if ( shelf.ProductName != name ) shelf.ProductName = name;
			if ( shelf.Price != price ) shelf.Price = price;
			if ( shelf.Stock != stock ) shelf.Stock = stock;
		}
	}

	private GameObject SpawnClerk( StoreSpawn spawn )
	{
		try
		{
			var rotation = Rotation.FromYaw( spawn.Spec.Yaw );
			var at = new Transform( spawn.Spec.Position - rotation.Forward * StoreSites.ClerkBehind, rotation );
			var go = GameObject.Clone( storeConfig.ClerkPrefab, new CloneConfig { Transform = at, StartEnabled = false } );
			if ( !go.IsValid() ) return null;
			go.Name = $"drn_store_clerk {spawn.Spec.Id}";
			go.Tags.Add( StoreFixtureTag );
			go.Flags |= GameObjectFlags.NotSaved;
			go.Components.Create<DrnStoreUse>().Site = spawn.Site.SiteKey;
			// Server's DrnBusinessNpc (on Assets' outfit prefabs) turns to its Yaw on start and stays at its post.
			SetBusinessNpcFacing( go, spawn.Spec.Yaw );
			go.Enabled = true;
			go.NetworkSpawn();
			return go;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] clerk for {spawn.Spec.Id} not spawned: {error.Message}" );
			return null;
		}
	}
}

// Gun permits: Government's "gun" permit, required at gun stores only when the store file's GunPermit is on.
public sealed partial class GameManager
{
	private bool StoreNeedsPermit( StoreSpawn spawn, Connection buyer ) =>
		storeConfig is { GunPermit: true } && spawn?.Spec.Kind == DrnStoreKind.Gun
		&& !DarkRPNext.Api.Rp.Government.HasPermit( buyer, "gun" );
}

// Activities' job challenges count each completed staffed sale for the seller (ignored when Activities is off).
public sealed partial class GameManager
{
	private static void StoreRecordSale( long seller )
	{
		try { DrnActivitiesHost.Record( seller, DrnActivityMetrics.Sale ); }
		catch ( Exception error ) { Log.Warning( $"[drn.stores] activities sale record skipped: {error.Message}" ); }
	}
}
