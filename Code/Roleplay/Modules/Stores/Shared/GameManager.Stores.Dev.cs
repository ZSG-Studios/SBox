using DarkRPNext;

// Editor dev session for stores (see DrnDevSession). Never compiled with SERVER and inert unless DrnDevSession.Active.
//   rp_dev_store [kind]          place a test store counter in front of you (default: a gun store)
//   rp_store_trade x <product>   while staffed, offer yourself a product: buy it from anywhere for 60 s
// Owner, on duty and markup follow Business's dev toggles (rp_dev_business owner|employee|duty 0|1, and the Dev General
// Store's markup) through GameManager.DevBusinessState, so there is one set of toggles.
// Prices are the dev shop's test prices with the store markup; money is the dev cash then the dev bank.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Grace period in the dev session, shorter than the default 60 s so the return can be watched.</summary>
	private const int DevStoreGraceSeconds = 15;

	private static bool DevStoreBuyerValid( string buyer ) =>
		DrnDevSession.Active && !string.IsNullOrWhiteSpace( buyer ) && buyer.Length <= 64;

	private static bool DevStoreBusinessValid( string business ) =>
		DrnDevSession.Active && StoreBusinessId( business );
	private (Guid Code, Guid Site, string Product, int Cost, double Expires)? devStoreQuote;

	private static DrnStoreSite DevTestStore( Scene scene ) =>
		DrnStoreSite.In( scene ).FirstOrDefault( x => x.SiteId?.StartsWith( "dev.", StringComparison.Ordinal ) == true );

	/// <summary>Per frame in the dev session: run the handover for the test store.</summary>
	internal void DevStoresTick()
	{
		DevBuiltInStoresTick();
		if ( DevSessionFor( Connection.Local ) is null || DevTestStore( Scene ) is not { } site ) return;
		var state = DevBusinessState;
		var (mode, ends) = DrnStoreRules.Next( site.Mode, site.GraceEnds, state.Owner, state.OnDuty ? 1 : 0,
			RealTime.NowDouble, DevStoreGraceSeconds );
		if ( mode != site.Mode ) Log.Info( $"[drn.stores dev] {site.SiteId}: {site.Mode} -> {mode}" );
		site.Mode = mode;
		site.GraceEnds = ends;
		site.Markup = DrnStoreRules.NpcMarkup( mode, state.Markup ) ?? DrnStoreRules.ClampMarkup( state.Markup );
		DevLabelShelves( site );
		DevStoreLotTick( site );
		DevStoreClerkTick( site );
	}

	private DrnStoreRefusal DevStoreActor( Connection caller, Guid siteKey, out DevProfile dev, out DrnStoreSite site )
	{
		site = null;
		dev = DevSessionFor( caller );
		if ( dev is null ) return DrnStoreRefusal.Unavailable;
		if ( !DevPaced( dev ) ) return DrnStoreRefusal.Busy;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || pawn.Health <= 0 ) return DrnStoreRefusal.NotAlive;
		site = DrnStoreSite.Find( Scene, siteKey );
		if ( site is null ) return DrnStoreRefusal.TooFar;
		var eye = pawn.EyeTransform.Position;
		var key = site.SiteKey;
		// In reach of the counter or one of its shelves.
		return eye.Distance( site.WorldPosition + Vector3.Up * 40f ) <= DrnStoreRules.UseDistance
			|| Scene.GetAll<DrnStoreShelf>().Any( x => x.IsValid() && x.Site == key
				&& eye.Distance( x.WorldPosition + Vector3.Up * 40f ) <= DrnStoreRules.UseDistance )
			? DrnStoreRefusal.None : DrnStoreRefusal.TooFar;
	}

	// Staffed dev stock: the dev player is the on-duty staff member and the customer. Wholesale is "paid" from a pretend
	// business account (logged only); a staffed sale takes one unit and logs the credit.
	private readonly Dictionary<string, int> devStoreStock = new( StringComparer.Ordinal );
	private readonly Dictionary<string, int> devStorePrices = new( StringComparer.Ordinal );

	private static bool DevStoreSells( DrnStoreMode mode ) => DrnStoreRules.NpcSells( mode ) || mode == DrnStoreMode.Staffed;

	// What the dev test store sells: the dev shop's products of its kind, or for a car store the dev cars into a pretend
	// garage of DevGarageLimit (as the host's CarPrices and GrantVehicle).
	private sealed record DevStoreItem( string Id, string Name, int Cost, int Limit );
	private static readonly DevStoreItem[] DevCars =
	{
		new( "drn.hatchback", "Yellow hatchback", 2500, DevGarageLimit ), new( "drn.hatchback_red", "Red hatchback", 2500, DevGarageLimit ),
		new( "drn.pickup", "Blue pickup", 3200, DevGarageLimit ), new( "drn.pickup_yellow", "Yellow pickup", 3200, DevGarageLimit )
	};
	private const int DevGarageLimit = 10;
	private int devGarageCars;

	private IEnumerable<DevStoreItem> DevStoreItems( DrnStoreSite site )
	{
		if ( site.Kind == DrnStoreKind.Car ) return DevCars.Where( x => !devStoreDisabled.Contains( x.Id ) );
		var categories = DrnStoreRules.Categories( site.Kind );
		return devProducts.Where( x => !devStoreDisabled.Contains( x.Id ) && categories.Contains( DevItem( x.Id )?.Category ?? DrnItemCategories.Misc ) )
			.Select( x => new DevStoreItem( x.Id, x.English, x.Cost, x.StockLimit ) );
	}

	private DevStoreItem DevStoreItemFor( DrnStoreSite site, string id ) => DevStoreItems( site ).FirstOrDefault( x => x.Id == id );

	private IEnumerable<(DevStoreItem Product, int Price)> DevStoreListed( DrnStoreSite site )
	{
		foreach ( var product in DevStoreItems( site ) )
			if ( DevStorePrice( site, product ) is int price ) yield return (product, price);
	}

	// The NPC price, or the staff price (default: the markup) clamped to [base, base + DefaultStaffMaxMarkup%] while stocked.
	private int? DevStorePrice( DrnStoreSite site, DevStoreItem product )
	{
		if ( DrnStoreRules.NpcSells( site.Mode ) ) return DrnStoreRules.Price( product.Cost, site.Markup );
		if ( site.Mode != DrnStoreMode.Staffed || devStoreStock.GetValueOrDefault( product.Id ) <= 0 ) return null;
		var ceiling = DrnStoreRules.Price( product.Cost, DrnStoreRules.DefaultStaffMaxMarkup ) ?? product.Cost;
		var price = devStorePrices.TryGetValue( product.Id, out var set ) ? set : DrnStoreRules.Price( product.Cost, site.Markup ) ?? product.Cost;
		return Math.Clamp( price, product.Cost, ceiling );
	}

	private IEnumerable<DrnStoreRow> DevStoreRows( DevProfile dev, DrnStoreSite site ) =>
		DevStoreListed( site ).Select( x => new DrnStoreRow( x.Product.Id, x.Product.Name, x.Price, x.Product.Limit,
			site.Kind == DrnStoreKind.Car ? devGarageCars : DevOwned( dev, x.Product.Id ),
			site.Mode == DrnStoreMode.Staffed ? devStoreStock.GetValueOrDefault( x.Product.Id ) : -1 ) );

	private void DevStoreRefuse( Guid request, DrnStoreRefusal refusal )
	{
		if ( refusal == DrnStoreRefusal.Busy || request == Guid.Empty || Connection.Local is not { } local ) return;
		using ( Rpc.FilterInclude( local ) ) ReceiveStoreRefusal( local.Id, request, (byte)refusal );
	}

	partial void DevStoreOpen( Connection caller, Guid site )
	{
		var refusal = DevStoreActor( caller, site, out var dev, out var store );
		if ( dev is null ) return;
		if ( refusal != DrnStoreRefusal.None ) { DevStoreRefuse( site, refusal ); return; }
		var rows = DevStoreSells( store.Mode ) ? DevStoreRows( dev, store ).ToArray() : Array.Empty<DrnStoreRow>();
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveStoreOpened( Connection.Local.Id, site, store.DisplayTitle, (byte)store.Kind, (byte)store.Mode, store.Markup, DrnStoreRules.Pack( rows ) );
	}

	partial void DevStoreQuote( Connection caller, Guid site, string productId, Guid request )
	{
		var refusal = DevStoreActor( caller, site, out var dev, out var store );
		if ( dev is null ) return;
		// A live dev trade lets you buy its product away from the counter, as a trade buyer does on a server.
		if ( refusal == DrnStoreRefusal.TooFar && store is not null && devStoreTrade is { } trade && trade.Product == productId
			&& trade.Site == site && RealTime.NowDouble <= trade.Expires && store.Mode == DrnStoreMode.Staffed ) refusal = DrnStoreRefusal.None;
		devStoreQuote = null;
		var row = refusal == DrnStoreRefusal.None ? DevStoreRows( dev, store ).FirstOrDefault( x => x.ProductId == productId ) : default;
		if ( refusal == DrnStoreRefusal.None && !DevStoreSells( store.Mode ) ) refusal = DrnStoreRefusal.Closed;
		else if ( refusal == DrnStoreRefusal.None && row.ProductId is null )
			refusal = store.Mode == DrnStoreMode.Staffed ? DrnStoreRefusal.OutOfStock : DrnStoreRefusal.NotListed;
		else if ( refusal == DrnStoreRefusal.None && row.Held >= row.Limit ) refusal = DrnStoreRefusal.Capacity;
		else if ( refusal == DrnStoreRefusal.None && row.Price > devCash + dev.Wallet ) refusal = DrnStoreRefusal.Funds;
		if ( refusal != DrnStoreRefusal.None ) { DevStoreRefuse( request, refusal ); return; }
		var code = Guid.NewGuid();
		devStoreQuote = (code, site, productId, row.Price, RealTime.NowDouble + DevQuoteSeconds);
		using ( Rpc.FilterInclude( Connection.Local ) ) ReceiveStoreReview( Connection.Local.Id, request, productId, row.Price, code );
	}

	partial void DevStoreConfirm( Connection caller, Guid code )
	{
		if ( DevSessionFor( caller ) is not { } dev || Connection.Local is not { } local ) return;
		var quote = devStoreQuote;
		devStoreQuote = null;
		var refusal = DrnStoreRefusal.None;
		DrnStoreSite store = null;
		if ( quote is not { } q || q.Code != code || RealTime.NowDouble > q.Expires ) refusal = DrnStoreRefusal.QuoteExpired;
		else if ( (store = DrnStoreSite.Find( Scene, q.Site )) is null ) refusal = DrnStoreRefusal.TooFar;
		else if ( !DevStoreSells( store.Mode ) ) refusal = DrnStoreRefusal.Closed;
		else if ( DevStoreRows( dev, store ).FirstOrDefault( x => x.ProductId == q.Product ).Price != q.Cost )
			refusal = store.Mode == DrnStoreMode.Staffed && devStoreStock.GetValueOrDefault( q.Product ) <= 0 ? DrnStoreRefusal.OutOfStock : DrnStoreRefusal.Changed;
		else if ( q.Cost > devCash + dev.Wallet ) refusal = DrnStoreRefusal.Funds;
		var product = quote?.Product ?? "";
		if ( refusal == DrnStoreRefusal.None )
		{
			// Cash first, then bank, as on a server.
			var fromCash = Math.Min( devCash, quote.Value.Cost );
			devCash -= fromCash;
			dev.Wallet -= quote.Value.Cost - fromCash;
			if ( store.Kind == DrnStoreKind.Car )
			{
				devGarageCars++;
				Log.Info( $"[drn.stores dev] {product} delivered to your garage ({devGarageCars}/{DevGarageLimit}); a server takes it out at M → Garage" );
			}
			else
			{
				dev.Inventory[product] = DevOwned( dev, product ) + 1;
				dev.InventoryRevision++;
			}
			if ( devStoreTrade?.Product == product ) devStoreTrade = null;
			DevBankLog( DrnBankActivityKind.Purchase, -fromCash, -(quote.Value.Cost - fromCash) );
			if ( store.Mode == DrnStoreMode.Staffed )
			{
				devStoreStock[product] = devStoreStock.GetValueOrDefault( product ) - 1;
				Log.Info( $"[drn.stores dev] sold 1 × {product} for ${quote.Value.Cost} at {store.SiteId} by you (staffed); "
					+ $"{devStoreStock[product]} left; the sale is credited to the business (tax, your cut, the rest)" );
			}
			else Log.Info( $"[drn.stores dev] bought 1 × {product} for ${quote.Value.Cost} at {store.SiteId} ({store.Mode}, +{store.Markup}%)" );
		}
		using ( Rpc.FilterInclude( local ) ) ReceiveStorePurchase( local.Id, code, refusal == DrnStoreRefusal.None, (byte)refusal, product );
		DevBankPush( dev );
	}

	// rp_store_trade in the dev session: you are both the on-duty seller and the buyer, so the player name is ignored. The
	// store screen opens with the product's row and for 60 s you can buy it anywhere, as a trade buyer on a server.
	private (Guid Site, string Product, double Expires)? devStoreTrade;

	partial void DevStoreTrade( Connection caller, string productId, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || Connection.Local is not { } local ) return;
		void Answer( DrnStoreRefusal why, string text )
		{
			Log.Info( $"[drn.stores dev] {text ?? DrnStoreRules.Reason( why )}" );
			if ( request == Guid.Empty ) return;
			using ( Rpc.FilterInclude( local ) ) ReceiveStoreTradeResult( local.Id, request, (byte)why, productId ?? "", "Test buyer (you)" );
		}
		var pawn = Player.FindLocalPlayer();
		if ( DevTestStore( Scene ) is not { } site || !pawn.IsValid()
			|| !(pawn.WorldPosition.Distance( site.WorldPosition ) <= DrnStoreRules.StaffServeDistance) ) { Answer( DrnStoreRefusal.TooFar, "Stand near the test store (rp_dev_store)." ); return; }
		if ( site.Kind == DrnStoreKind.Car ) { Answer( DrnStoreRefusal.NotListed, "Cars are sold at the counter." ); return; }
		if ( site.Mode != DrnStoreMode.Staffed ) { Answer( DrnStoreRefusal.Closed, "Trades work only while staff run the store: rp_dev_business owner 1 and duty 1." ); return; }
		var rows = DevStoreRows( dev, site ).Where( x => x.ProductId == productId ).ToArray();
		if ( rows.Length == 0 ) { Answer( DrnStoreRefusal.OutOfStock, null ); return; }
		devStoreTrade = (site.SiteKey, productId, RealTime.NowDouble + 60);
		using ( Rpc.FilterInclude( local ) )
			ReceiveStoreOpened( local.Id, site.SiteKey, site.DisplayTitle, (byte)site.Kind, (byte)site.Mode, site.Markup, DrnStoreRules.Pack( rows ) );
		Answer( DrnStoreRefusal.None, $"offered {rows[0].Name} for {DrnMoney.Text( rows[0].Price )} to yourself; buy it within 60 s from anywhere" );
	}

	partial void DevStoreCancel( Connection caller, Guid code )
	{
		if ( DevSessionFor( caller ) is not null && devStoreQuote?.Code == code ) devStoreQuote = null;
	}

	partial void DevStoreEdit( Connection caller, string action, string kind, string id, string title )
	{
		if ( DevSessionFor( caller ) is null ) return;
		Log.Info( action == "list" && DevTestStore( Scene ) is { } site
			? $"[drn.stores dev] {site.SiteId} · {DrnStoreRules.KindName( site.Kind )} · {site.Mode} +{site.Markup}%"
			: "[drn.stores dev] Site editing runs on a dedicated host; in the dev session use rp_dev_store." );
	}

	// rp_store_stock / restock / price / shelf / unshelf against the dev test store. Needs rp_dev_business duty 1.
	partial void DevStoreStaff( Connection caller, string action, string productId, int amount )
	{
		if ( DevSessionFor( caller ) is null ) return;
		var pawn = Player.FindLocalPlayer();
		if ( DevTestStore( Scene ) is not { } site || !pawn.IsValid()
			|| !(pawn.WorldPosition.Distance( site.WorldPosition ) <= DrnStoreRules.StaffServeDistance) )
		{
			Log.Info( "[drn.stores dev] Stand near the test store (rp_dev_store)." );
			return;
		}
		if ( !DevBusinessState.OnDuty ) { Log.Info( "[drn.stores dev] Go on duty first: rp_dev_business duty 1." ); return; }
		var product = DevStoreItemFor( site, productId );
		var listed = product is not null;
		switch ( action )
		{
			case "stock":
				var lines = devStoreStock.Where( x => x.Value > 0 ).Select( x => $"{x.Key} · {x.Value} left · {DrnMoney.Text( devStorePrices.GetValueOrDefault( x.Key ) )}" );
				Log.Info( "[drn.stores dev] stock: " + string.Join( "; ", lines.DefaultIfEmpty( "none" ) ) );
				return;
			case "restock" when !listed:
			case "price" when !listed:
			case "shelf" when !listed:
				Log.Info( $"[drn.stores dev] {DrnStoreRules.Reason( DrnStoreRefusal.NotListed )}" );
				return;
			case "restock":
				if ( amount is < 1 or > 500 ) { Log.Info( "[drn.stores dev] Restock 1 to 500 units at a time." ); return; }
				Log.Info( DevRestock( site, product, amount ) );
				return;
			case "price":
				var ceiling = DrnStoreRules.Price( product.Cost, DrnStoreRules.DefaultStaffMaxMarkup ) ?? product.Cost;
				if ( amount < product.Cost || amount > ceiling ) { Log.Info( $"[drn.stores dev] Set a price from ${product.Cost} to ${ceiling}." ); return; }
				devStorePrices[product.Id] = amount;
				Log.Info( $"[drn.stores dev] {product.Id} now sells for ${amount} while staff serve" );
				return;
			case "shelf":
				var forward = pawn.EyeTransform.Forward.WithZ( 0 ).Normal;
				var go = Scene.CreateObject( false );
				go.Name = $"drn_store_shelf (dev) {product.Id}";
				go.Flags |= GameObjectFlags.NotSaved;
				go.WorldPosition = pawn.WorldPosition + forward * 80f;
				go.WorldRotation = Rotation.LookAt( -forward );
				var model = Model.Load( DrnStoreShelf.DefaultModel );
				if ( model is null || model.IsError ) model = Model.Load( DrnStoreSite.FallbackCounterModel );
				go.Components.Create<ModelRenderer>().Model = model;
				go.Components.Create<ModelCollider>().Model = model;
				var shelf = go.Components.Create<DrnStoreShelf>();
				shelf.Site = site.SiteKey;
				shelf.ProductId = product.Id;
				shelf.ProductName = product.Name;
				go.Enabled = true;
				Log.Info( $"[drn.stores dev] placed a {product.Id} shelf" );
				return;
			case "unshelf":
				var eye = pawn.EyeTransform;
				var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * DrnStoreRules.UseDistance ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
				if ( hit.GameObject?.Components.GetInAncestorsOrSelf<DrnStoreShelf>() is { } target ) target.GameObject.Destroy();
				else Log.Info( "[drn.stores dev] Look at a shelf to remove it." );
				return;
		}
	}

	// Structured stock for the dev session: business "dev.store" (Business's Dev General Store) or the test store's site
	// id names the rp_dev_store test store. Needs rp_dev_business duty 1, as staff need duty on a server.
	private DrnStoreSite DevStockStore( Connection caller, string business, out DrnStoreRefusal refusal )
	{
		refusal = DrnStoreRefusal.Unavailable;
		if ( DevSessionFor( caller ) is not { } dev ) return null;
		if ( !DevPaced( dev ) ) { refusal = DrnStoreRefusal.Busy; return null; }
		var site = DevTestStore( Scene );
		if ( site is null || (business != "dev.store" && business != site.SiteId) ) return null;
		// As on a server: stock and prices are managed from the business screen on duty or not, by a role that may.
		// Of the dev roles that is the owner; the test clerk only sells.
		refusal = DevBusinessState.Owner ? DrnStoreRefusal.None : DrnStoreRefusal.NoPermission;
		return refusal == DrnStoreRefusal.None ? site : null;
	}

	private void DevStoreStaffReply( Guid request, DrnStoreRefusal refusal, string productId )
	{
		if ( refusal == DrnStoreRefusal.Busy || Connection.Local is not { } local ) return;
		using ( Rpc.FilterInclude( local ) ) ReceiveStoreStaffResult( local.Id, request, (byte)refusal, productId ?? "" );
	}

	partial void DevStoreStockList( Connection caller, string business, Guid request )
	{
		if ( DevStockStore( caller, business, out var refusal ) is not { } site ) { DevStoreStaffReply( request, refusal, "" ); return; }
		var rows = DevStoreItems( site ).Select( x =>
		{
			var max = DrnStoreRules.Price( x.Cost, DrnStoreRules.DefaultStaffMaxMarkup ) ?? x.Cost;
			var price = Math.Clamp( devStorePrices.TryGetValue( x.Id, out var set ) ? set : DrnStoreRules.Price( x.Cost, site.Markup ) ?? x.Cost, x.Cost, max );
			return new DrnStoreStockRow( x.Id, x.Name, x.Cost, price, max, devStoreStock.GetValueOrDefault( x.Id ) );
		} );
		using ( Rpc.FilterInclude( Connection.Local ) ) ReceiveStoreStock( Connection.Local.Id, request, business, DrnStoreRules.PackStock( rows ) );
	}

	partial void DevStoreStockChange( Connection caller, string action, string business, string productId, int amount, Guid request )
	{
		if ( DevStockStore( caller, business, out var refusal ) is not { } site ) { DevStoreStaffReply( request, refusal, productId ); return; }
		var product = DevStoreItemFor( site, productId );
		if ( product is null ) refusal = DrnStoreRefusal.NotListed;
		else if ( action == "restock" )
		{
			if ( amount is < 1 or > 500 || devStoreStock.GetValueOrDefault( product.Id ) + (long)devStoreOnOrder.GetValueOrDefault( product.Id ) + amount > 10_000 )
				refusal = DrnStoreRefusal.OutOfBounds;
			else Log.Info( DevRestock( site, product, amount ) );
		}
		else
		{
			var max = DrnStoreRules.Price( product.Cost, DrnStoreRules.DefaultStaffMaxMarkup ) ?? product.Cost;
			if ( amount < product.Cost || amount > max ) refusal = DrnStoreRefusal.OutOfBounds;
			else devStorePrices[product.Id] = amount;
		}
		DevStoreStaffReply( request, refusal, productId );
	}

	// Shelf prompt labels for the dev test store, as the host does each second.
	private void DevLabelShelves( DrnStoreSite site )
	{
		foreach ( var shelf in Scene.GetAll<DrnStoreShelf>() )
		{
			if ( !shelf.IsValid() || shelf.Site != site.SiteKey ) continue;
			var product = DevStoreItemFor( site, shelf.ProductId );
			shelf.Price = product is null ? 0 : DevStorePrice( site, product ) ?? 0;
			shelf.Stock = site.Mode == DrnStoreMode.Staffed ? devStoreStock.GetValueOrDefault( shelf.ProductId ) : -1;
		}
	}

	[ConCmd( "rp_dev_store", Help = "Editor dev session only: place a test store counter in front of you. rp_dev_store [general|gun|hardware|armour|car]" )]
	public static void DevPlaceStore( string kind = "gun" )
	{
		if ( Current is not { } manager || manager.DevSessionFor( Connection.Local ) is null ) return;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !StoreKindText( kind, out var storeKind ) ) return;
		DevTestStore( manager.Scene )?.GameObject.Destroy();
		manager.DevClearStoreLot();
		manager.DevClearStoreClerk();
		var forward = pawn.EyeTransform.Forward.WithZ( 0 ).Normal;
		var go = manager.Scene.CreateObject( false );
		go.Name = "drn_store (dev)";
		go.Flags |= GameObjectFlags.NotSaved;
		go.WorldPosition = pawn.WorldPosition + forward * 96f;
		go.WorldRotation = Rotation.LookAt( -forward );
		var model = Model.Load( DrnStoreSite.DefaultCounterModel );
		if ( model is null || model.IsError ) model = Model.Load( DrnStoreSite.FallbackCounterModel );
		go.Components.Create<ModelRenderer>().Model = model;
		go.Components.Create<ModelCollider>().Model = model;
		var site = go.Components.Create<DrnStoreSite>();
		site.SiteId = "dev." + storeKind.ToString().ToLowerInvariant();
		site.Kind = storeKind;
		site.Title = "Test " + DrnStoreRules.KindName( storeKind ).ToLowerInvariant();
		site.Mode = DevBusinessState.Owner ? DrnStoreMode.OwnerAway : DrnStoreMode.City;
		go.Components.Create<DrnStoreUse>().Site = go.Id;
		go.Enabled = true;
		if ( storeKind == DrnStoreKind.Car )
			manager.devStoreLot = (go.WorldPosition + go.WorldRotation.Right * 520f, go.WorldRotation.Yaw(), 3);
		Log.Info( $"[drn.stores dev] placed {site.Title} ({site.SiteId}). Use it to open the store." );
	}

	private static bool StoreKindText( string text, out DrnStoreKind kind )
	{
		kind = DrnStoreKind.Gun;
		switch ( text?.Trim().ToLowerInvariant() )
		{
			case "" or null or "gun": return true;
			case "general": kind = DrnStoreKind.General; return true;
			case "hardware": kind = DrnStoreKind.Hardware; return true;
			case "armour" or "armor": kind = DrnStoreKind.Armour; return true;
			case "car": kind = DrnStoreKind.Car; return true;
			default: return false;
		}
	}
#endif
}

#if !SERVER
namespace DarkRPNext
{
	/// <summary>Runs the dev store handover each frame in the editor dev session only.</summary>
	internal sealed class DrnStoresDevSystem : GameObjectSystem<DrnStoresDevSystem>
	{
		public DrnStoresDevSystem( Scene scene ) : base( scene )
		{
			if ( !Application.IsDedicatedServer && !scene.IsEditor ) Listen( Stage.StartUpdate, 3, Tick, "Stores dev" );
		}

		private void Tick()
		{
			if ( GameManager.Current is not { } manager || manager.Scene != Scene ) return;
			if ( !DrnDevSession.Active ) { manager.DevClearBuiltInStores(); return; }
			try { manager.DevStoresTick(); }
			catch ( Exception e ) { Log.Warning( $"Dev store tick skipped: {e.Message}" ); }
		}
	}
}
#endif

// The dev car lot (R-32): rp_dev_store car also lays out a 3-bay lot beside the counter, with bollards and a display car
// per car the test dealer sells now (the dev buggy), rebuilt when the mode or the dev stock changes. Local objects only.
public sealed partial class GameManager
{
#if !SERVER
	private (Vector3 Centre, float Yaw, int Bays)? devStoreLot;
	private GameObject devStoreLotEdge;
	private readonly List<GameObject> devStoreLotCars = new();
	private string devStoreLotShown;

	private void DevClearStoreLot()
	{
		if ( devStoreLotEdge.IsValid() ) devStoreLotEdge.Destroy();
		devStoreLotEdge = null;
		foreach ( var car in devStoreLotCars ) if ( car.IsValid() ) car.Destroy();
		devStoreLotCars.Clear();
		devStoreLotShown = null;
		devStoreLot = null;
	}

	private void DevStoreLotTick( DrnStoreSite site )
	{
		if ( site.Kind != DrnStoreKind.Car || devStoreLot is not { } lot ) return;
		if ( !devStoreLotEdge.IsValid() )
		{
			devStoreLotEdge = BuildStoreLotBollards( Scene, "drn_store_lot_edge (dev)", lot.Centre, lot.Yaw, lot.Bays );
			if ( devStoreLotEdge.IsValid() ) devStoreLotEdge.Enabled = true;
		}
		IEnumerable<string> listed = site.Mode == DrnStoreMode.Staffed
			? DevStoreItems( site ).Where( x => devStoreStock.GetValueOrDefault( x.Id ) > 0 ).Select( x => x.Id )
			: DrnStoreRules.NpcSells( site.Mode ) ? DevStoreItems( site ).Select( x => x.Id ) : Enumerable.Empty<string>();
		var shown = DrnStoreLot.Display( listed, lot.Bays );
		var key = string.Join( ",", shown );
		if ( key == devStoreLotShown ) return;
		foreach ( var old in devStoreLotCars ) if ( old.IsValid() ) old.Destroy();
		devStoreLotCars.Clear();
		devStoreLotShown = key;
		for ( var bay = 0; bay < shown.Count; bay++ )
		{
			var car = BuildStoreLotCar( Scene, $"drn_store_lot_car (dev) {bay}", OwnedVehicleModels.Find( shown[bay] ),
				StoreLotPose( lot.Centre, lot.Yaw, DrnStoreLot.Bay( bay, lot.Bays ) ) );
			if ( car is null ) continue;
			car.Enabled = true;
			devStoreLotCars.Add( car );
		}
		Log.Info( $"[drn.stores dev] lot shows {(shown.Count == 0 ? "no cars" : string.Join( ", ", shown ))}" );
	}
#endif
}
