// Every call below enters the game's own store code.
public sealed partial class GameManager
{
	private static int failures, count;
	private static void Check( bool ok, string what )
	{
		count++;
		if ( ok ) return;
		failures++;
		Console.WriteLine( "FAIL " + what );
	}

	// Business as Stores sees it: a ledger of receipts, so a repeated receipt never pays twice.
	private sealed class Books : IStoreBusiness, IStoreStaffBusiness, IStoreDirectSale
	{
		public readonly Dictionary<Guid, long> Markups = new(), Sales = new(), Wholesale = new(), NpcCars = new(), StaffCars = new();
		public readonly HashSet<long> Staff = new(), Stockers = new(), Pricers = new();
		public bool MarkupDown, WholesaleBroke, Landed;
		public StoreCreditResult Credit = StoreCreditResult.Credited;
		public int CreditCalls, SaleThrows;
		public Connection LastCreditSeller;
		public DrnStoreRefusal CarAnswer = DrnStoreRefusal.None;
		public string Register( string s, DrnStoreKind k, string t, string g, Vector3 p ) => "shop.one";
		public bool IsOwned = true;
		public bool Owned( string id ) => IsOwned;
		public int Rate = 25;
		public int Markup( string id ) => Rate;
		public DrnStoreMode? Answer;
		public DrnStoreMode? Staffing( string id ) => Answer;
		public bool CreditMarkup( string id, long amount, Guid receipt ) { if ( MarkupDown ) return false; Markups.TryAdd( receipt, amount ); return true; }
		public bool CanSell( string id, Connection c ) => Staff.Contains( c.SteamId.Value );
		public bool CanStock( string id, Connection c ) => Stockers.Contains( c.SteamId.Value );
		public bool CanPrice( string id, Connection c ) => Pricers.Contains( c.SteamId.Value );
		public bool CreditSale( string id, Connection seller, int amount, Guid receipt ) => CreditSaleOnce( id, seller, amount, receipt ) == StoreCreditResult.Credited;
		public StoreCreditResult CreditSaleOnce( string id, Connection seller, int amount, Guid receipt )
		{
			CreditCalls++;
			LastCreditSeller = seller;
			if ( Credit == StoreCreditResult.Credited ) Sales.TryAdd( receipt, amount );
			return Credit;
		}
		public bool PayWholesale( string id, Connection c, int amount, Guid receipt ) { if ( WholesaleBroke ) return false; Wholesale.TryAdd( receipt, amount ); return true; }
		private DrnStoreRefusal Car( Dictionary<Guid, long> into, int price, Guid receipt )
		{
			if ( CarAnswer != DrnStoreRefusal.None ) return CarAnswer;
			if ( Landed ) into.TryAdd( receipt, price );
			if ( SaleThrows > 0 ) { SaleThrows--; throw new IOException( "lost acknowledgement" ); }
			into.TryAdd( receipt, price );
			return DrnStoreRefusal.None;
		}
		public DrnStoreRefusal NpcSale( string id, Connection buyer, int basePrice, int price, Guid receipt ) => Car( NpcCars, price, receipt );
		public DrnStoreRefusal StaffSale( string id, Connection seller, Connection buyer, int price, Guid receipt ) => Car( StaffCars, price, receipt );
	}

	private Books books;
	private IDisposable bound;
	private StoreSpawn store;
	private Connection buyer, clerk;
	private long nextAccount = 100;

	private Connection Join( string name, float x, int bank = 1000, int cash = 0 )
	{
		var c = new Connection { SteamId = new( nextAccount++ ), DisplayName = name };
		Connection.All.Add( c );
		sessions[c.Id] = new Session( new Route( 1 ) );
		pawns[c.Id] = new Player { Scene = Scene, WorldPosition = new( x, 0, 0 ) };
		pawns[c.Id].Network.Owner = c;
		Accounts.Profiles[c.Id] = new Profile { Account = (long)c.SteamId.Value, Balance = bank, Cash = cash };
		return c;
	}

	private static GameManager World( DrnStoreKind kind = DrnStoreKind.General, DrnStoreMode mode = DrnStoreMode.City )
	{
		Connection.All.Clear();
		FileSystem.Data.Files.Clear();
		Log.Lines.Clear();
		DrnActivitiesHost.Sales.Clear();
		PurchaseEvents.Sent.Clear();
		PurchaseAdmissionRules.Allow = true;
		DarkRPNext.Api.Rp.Government.Gun = false;
		garage.Clear(); garageFull = false; grantFailures = 0;
		var m = new GameManager();
		Current = m;
		m.Accounts = new AccountBook();
		m.books = new Books();
		m.bound = StoreBusiness.Bind( m.books );
		ShopStartup.Value = new ShopStartup();
		ShopStartup.Value.List( "food.apple", "Apple", 100 );
		ShopStartup.Value.List( "gun.pistol", "Pistol", 200 );
		m.storeConfig = StoreSites.Default( "test" ) with { GunPermit = true };
		var site = new DrnStoreSite { Kind = kind, Mode = mode, Scene = m.Scene };
		m.store = new StoreSpawn { Spec = new StoreSiteSpec( "downtown.store", kind, "Corner Store", new Vector3( 0, 0, 0 ), 0, "", Array.Empty<string>() ), Site = site, Stock = new StoreStock( "downtown.store" ) };
		m.store.Stock.Load( out _ );
		m.storeSpawns.Add( m.store );
		m.buyer = m.Join( "Bea", 50 );
		m.clerk = m.Join( "Cal", 60 );
		return m;
	}

	private void Later( double seconds = 1 ) => RealTime.NowDouble += seconds;
	private Guid Key => store.Site.SiteKey;
	private string Last( Connection c ) => sent.TryGetValue( c.Id, out var list ) && list.Count > 0 ? list[^1] : "";
	private Profile Held( Connection c ) => Accounts.Get( c.Id );
	private Guid Quote( Connection c, string id ) { reviewCode = Guid.Empty; Later(); StoreQuoteOnHost( c, Key, id, Guid.NewGuid() ); return reviewCode; }
	private void Confirm( Connection c, Guid code ) { Later(); StoreConfirmOnHost( c, code ); }
	private void Staff( Connection c, string action, string id, int amount ) { Later(); StoreStaffOnHost( c, action, id, amount ); }

	public static int RunChecks()
	{
		Npc();
		Staffed();
		Credits();
		Trading();
		CarSales();
		Shelving();
		Handovers();
		LiveRows();
		Console.WriteLine( failures == 0 ? $"CommerceStores passed {count} checks" : $"{failures} of {count} CommerceStores checks FAILED" );
		return failures == 0 ? 0 : 1;
	}

	// B-48 (LocalRun 64 and 66): the unowned gun dealer at +25%, then a buyer 30 s and 61 s after the last staff member leaves.
	private static void LiveRows()
	{
		var m = World( DrnStoreKind.Gun );
		m.storeConfig = m.storeConfig with { GunPermit = false };
		var code = m.Quote( m.buyer, "gun.pistol" );
		Check( code != Guid.Empty && m.reviewCost == 250, "row 64: the unowned gun dealer's NPC asks base + 25%" );
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.books.Markups.Values.Sum() == 50, "row 64: bought once, and the 25% is credited as the store's markup" );

		var site = m.store.Site;
		(site.BusinessId, m.books.IsOwned, m.books.Rate) = (null, true, 40);
		m.books.Answer = DrnStoreMode.Staffed;
		m.Handover( m.store );
		m.books.Answer = null; // Stores' own 60 s clock from here
		m.Handover( m.store );
		m.Later( 28 ); m.Handover( m.store );
		m.Quote( m.buyer, "gun.pistol" );
		Check( site.Mode == DrnStoreMode.Grace && m.store.Clerk is null && m.Last( m.buyer ) == "refused Closed" && m.Accounts.Debits == 1,
			"row 66: at 30 s nobody serves and nothing can be bought" );
		m.Later( 31 ); m.Handover( m.store );
		code = m.Quote( m.buyer, "gun.pistol" );
		Check( site.Mode == DrnStoreMode.OwnerAway && m.store.Clerk.IsValid() && code != Guid.Empty && m.reviewCost == 280,
			"row 66: at 61 s the NPC is back and sells at the owner's markup" );
	}

	private static void Npc()
	{
		var m = World();
		m.Later(); m.OpenStoreOnHost( m.buyer, m.Key );
		Check( m.Last( m.buyer ) == "opened" && m.openedRows.Contains( "food.apple" ) && m.openedRows.Contains( "125" ) && !m.openedRows.Contains( "gun.pistol" ),
			"open: a general store lists its own category at base + 25%" );
		m.pawns[m.buyer.Id].WorldPosition = new( 900, 0, 0 );
		m.Later(); m.OpenStoreOnHost( m.buyer, m.Key );
		Check( m.Last( m.buyer ) == "refused TooFar", "open: out of range is refused" );
		m.pawns[m.buyer.Id].WorldPosition = new( 100, 0, 0 );
		m.Scene.Trace.Result = new( true, 10, new GameObject(), Vector3.Up, default, false );
		m.Later(); m.OpenStoreOnHost( m.buyer, m.Key );
		Check( m.Last( m.buyer ) == "refused TooFar", "open: a wall between is refused" );
		m.Scene.Trace.Result = default;
		m.pawns[m.buyer.Id].Health = 0;
		m.Later(); m.OpenStoreOnHost( m.buyer, m.Key );
		Check( m.Last( m.buyer ) == "refused NotAlive", "open: a dead player is refused" );
		m.pawns[m.buyer.Id].Health = 100;

		m.Accounts.Profiles[m.buyer.Id].Cash = 50;
		var code = m.Quote( m.buyer, "food.apple" );
		Check( code != Guid.Empty && m.reviewCost == 125 && m.Accounts.Debits == 0, "quote: the price is shown and nothing is charged" );
		m.Confirm( m.buyer, code );
		var p = m.Held( m.buyer );
		Check( m.Accounts.Debits == 1 && p.Cash == 0 && p.Balance == 925 && p.Inventory["food.apple"] == 1, "confirm: cash first then bank, one item" );
		Check( m.Last( m.buyer ) == "purchase True None food.apple" && PurchaseEvents.Sent.Count == 1, "confirm: the buyer is answered and the purchase published" );
		Check( m.books.Markups.Count == 1 && m.books.Markups.Values.Single() == 25 && !m.books.Markups.ContainsKey( p.Receipt )
			&& m.books.Markups.ContainsKey( StoreSettlementReceipt( p.Receipt ) ), "confirm: the markup is credited once under the settlement receipt" );
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.Last( m.buyer ).StartsWith( "purchase False QuoteExpired" ), "confirm: a resent code buys nothing" );

		code = m.Quote( m.buyer, "food.apple" );
		m.store.Site.Markup = 40;
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.Last( m.buyer ).StartsWith( "purchase False Changed" ), "confirm: a price changed since the quote charges nothing" );
		m.store.Site.Markup = 25;
		code = m.Quote( m.buyer, "food.apple" );
		ShopStartup.Value.List( "food.apple", "Apple", 100 );
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.Last( m.buyer ).StartsWith( "purchase False Changed" ), "confirm: a republished listing charges nothing" );
		code = m.Quote( m.buyer, "food.apple" );
		RealTime.NowDouble += 31;
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.Last( m.buyer ).StartsWith( "purchase False QuoteExpired" ), "confirm: an old quote charges nothing" );
		code = m.Quote( m.buyer, "food.apple" );
		PurchaseAdmissionRules.Allow = false;
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.Last( m.buyer ).StartsWith( "purchase False Declined" ), "confirm: an addon rule can decline" );
		PurchaseAdmissionRules.Allow = true;
		code = m.Quote( m.buyer, "food.apple" );
		m.Later(); m.StoreCancelOnHost( m.buyer, code );
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1, "cancel: a cancelled quote buys nothing" );

		m.Quote( m.buyer, "gun.pistol" );
		Check( m.Last( m.buyer ) == "refused NotListed", "quote: another kind's product is not listed" );
		m.Accounts.Profiles[m.buyer.Id].Balance = 10;
		m.Quote( m.buyer, "food.apple" );
		Check( m.Last( m.buyer ) == "refused Funds", "quote: too little money" );
		m.store.Site.Mode = DrnStoreMode.Closed;
		m.Quote( m.buyer, "food.apple" );
		Check( m.Last( m.buyer ) == "refused Closed", "quote: a closed store sells nothing" );

		m = World( DrnStoreKind.Gun );
		m.Quote( m.buyer, "gun.pistol" );
		Check( m.Last( m.buyer ) == "refused NoPermit", "gun store: no permit, no quote" );
		DarkRPNext.Api.Rp.Government.Gun = true;
		code = m.Quote( m.buyer, "gun.pistol" );
		DarkRPNext.Api.Rp.Government.Gun = false;
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 0 && m.Last( m.buyer ).StartsWith( "purchase False NoPermit" ), "gun store: a permit lost before confirm charges nothing" );

		m = World();
		m.books.MarkupDown = true;
		code = m.Quote( m.buyer, "food.apple" );
		m.Confirm( m.buyer, code );
		Check( m.storeMarkups.Count == 1 && m.books.Markups.Count == 0, "markup: a failed credit is kept" );
		m.RetryStoreMarkups();
		Check( m.storeMarkups.Single().Tries == 1, "markup: not retried before its time" );
		m.books.MarkupDown = false;
		m.Later( 11 ); m.RetryStoreMarkups();
		Check( m.storeMarkups.Count == 0 && m.books.Markups.Values.Single() == 25, "markup: the retry credits it" );
	}

	private GameManager Stocked( int units = 3 )
	{
		books.Staff.Add( clerk.SteamId.Value );
		books.Stockers.Add( clerk.SteamId.Value );
		books.Pricers.Add( clerk.SteamId.Value );
		Staff( clerk, "restock", "food.apple", units );
		return this;
	}

	private static void Staffed()
	{
		var m = World( mode: DrnStoreMode.Staffed );
		m.Staff( m.clerk, "restock", "food.apple", 3 );
		Check( m.Last( m.clerk ) == "say noPermission" && m.books.Wholesale.Count == 0, "restock: needs the Stock permission" );
		m.Stocked();
		Check( m.books.Wholesale.Values.Single() == 300 && m.store.Stock.Units( "food.apple" ) == 3 && m.Last( m.clerk ).StartsWith( "say bought 3" ),
			"restock: paid at base price and stocked by the same receipt" );
		Check( m.store.Stock.Seen( m.books.Wholesale.Keys.Single() ), "restock: journal receipt is the payment receipt" );
		var reloaded = new StoreStock( "downtown.store" );
		Check( reloaded.Load( out _ ) && reloaded.Units( "food.apple" ) == 3, "restock: the journal replays" );
		m.Staff( m.clerk, "restock", "food.apple", 501 );
		Check( m.books.Wholesale.Count == 1 && m.Last( m.clerk ).StartsWith( "say restockRange" ), "restock: over 500 units refused" );
		m.Staff( m.clerk, "restock", "gun.pistol", 1 );
		Check( m.books.Wholesale.Count == 1, "restock: a product this store does not sell is refused" );
		m.books.WholesaleBroke = true;
		m.Staff( m.clerk, "restock", "food.apple", 2 );
		Check( m.store.Stock.Units( "food.apple" ) == 3 && m.Last( m.clerk ).StartsWith( "say businessCantPay" ), "restock: an unpaid order adds nothing" );
		m.books.WholesaleBroke = false;
		m.pawns[m.clerk.Id].WorldPosition = new( 900, 0, 0 );
		m.Staff( m.clerk, "restock", "food.apple", 1 );
		Check( m.books.Wholesale.Count == 1 && m.Last( m.clerk ) == "say standInStore", "restock: the console command needs the staff member in the store" );
		m.pawns[m.clerk.Id].WorldPosition = new( 60, 0, 0 );

		m.Staff( m.clerk, "price", "food.apple", 201 );
		Check( m.store.Stock.StaffPrice( "food.apple" ) is null && m.Last( m.clerk ).StartsWith( "say priceRange" ), "price: above base + 100% refused" );
		m.Staff( m.clerk, "price", "food.apple", 99 );
		Check( m.store.Stock.StaffPrice( "food.apple" ) is null, "price: below base refused" );
		m.Staff( m.clerk, "price", "food.apple", 180 );
		Check( m.store.Stock.StaffPrice( "food.apple" ) == 180, "price: a staff price is journaled" );
		m.Later(); m.StoreStockListOnHost( m.clerk, "shop.one", Guid.NewGuid() );
		Check( m.Last( m.clerk ) == "stock" && m.stockPacked.Contains( "180" ), "manager page: stock list carries the price" );
		m.Later(); m.StoreStockListOnHost( m.buyer, "shop.one", Guid.NewGuid() );
		Check( m.Last( m.buyer ) == "staff NoPermission", "manager page: a customer is refused" );
		m.Later(); m.StoreStockChangeOnHost( m.buyer, "price", "shop.one", "food.apple", 110, Guid.NewGuid() );
		Check( m.Last( m.buyer ) == "staff NoPermission" && m.store.Stock.StaffPrice( "food.apple" ) == 180, "manager page: a customer cannot price" );
		m.Later(); m.StoreStockChangeOnHost( m.clerk, "restock", "shop.one", "food.apple", 1, Guid.NewGuid() );
		Check( m.Last( m.clerk ) == "staff None" && m.store.Stock.Units( "food.apple" ) == 4, "manager page: restock" );

		var code = m.Quote( m.buyer, "food.apple" );
		Check( code != Guid.Empty && m.reviewCost == 180, "staffed quote: the staff price" );
		m.Confirm( m.buyer, code );
		var receipt = m.Held( m.buyer ).Receipt;
		Check( m.Held( m.buyer ).Balance == 820 && m.store.Stock.Units( "food.apple" ) == 3 && m.store.Stock.Seen( receipt ),
			"staffed sale: charged once, one unit leaves stock under the purchase receipt" );
		Check( m.books.Sales.Count == 1 && m.books.Sales[StoreSettlementReceipt( receipt )] == 180 && m.books.LastCreditSeller == m.clerk
			&& m.books.Markups.Count == 0, "staffed sale: the business is credited for the seller, no NPC markup" );
		Check( DrnActivitiesHost.Sales.SequenceEqual( new[] { (long)m.clerk.SteamId.Value } ), "staffed sale: counted for the seller's challenge" );

		code = m.Quote( m.buyer, "food.apple" );
		m.pawns[m.clerk.Id].WorldPosition = new( 900, 0, 0 );
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.Last( m.buyer ).StartsWith( "purchase False NoStaff" ), "staffed confirm: the seller left" );
		m.Quote( m.buyer, "food.apple" );
		Check( m.Last( m.buyer ) == "refused NoStaff", "staffed quote: nobody serving" );
		m.pawns[m.clerk.Id].WorldPosition = new( 60, 0, 0 );
		m.Quote( m.clerk, "food.apple" );
		Check( m.Last( m.clerk ) == "refused NoStaff", "staffed quote: staff cannot sell to themselves" );
		code = m.Quote( m.buyer, "food.apple" );
		while ( m.store.Stock.Units( "food.apple" ) > 0 )
			m.store.Stock.Append( StoreStockKind.Sold, "food.apple", -1, 180, Guid.NewGuid(), 1 );
		m.Confirm( m.buyer, code );
		Check( m.Accounts.Debits == 1 && m.Last( m.buyer ).StartsWith( "purchase False OutOfStock" ), "staffed confirm: sold out meanwhile" );
		m.Quote( m.buyer, "food.apple" );
		Check( m.Last( m.buyer ) == "refused OutOfStock", "staffed quote: out of stock" );
	}

	private static void Credits()
	{
		GameManager Sold( StoreCreditResult answer )
		{
			var m = World( mode: DrnStoreMode.Staffed ).Stocked();
			m.books.Credit = answer;
			m.Confirm( m.buyer, m.Quote( m.buyer, "food.apple" ) );
			return m;
		}
		var m = Sold( StoreCreditResult.Retry );
		Check( m.storeCredits.Count == 1 && m.books.CreditCalls == 1 && m.books.Sales.Count == 0, "credit: an unavailable business is queued" );
		m.RetryStoreCredits();
		Check( m.books.CreditCalls == 1, "credit: not retried before its time" );
		var settlement = StoreSettlementReceipt( m.Held( m.buyer ).Receipt );
		Connection.All.Remove( m.clerk );
		m.books.Credit = StoreCreditResult.Credited;
		m.Later( 11 ); m.RetryStoreCredits();
		Check( m.storeCredits.Count == 0 && m.books.Sales.Keys.Single() == settlement && m.books.LastCreditSeller is null,
			"credit: the retry uses the same receipt, without a cut once the seller left" );
		m = Sold( StoreCreditResult.Retry );
		for ( var i = 0; i < 40; i++ ) { m.Later( 11 ); m.RetryStoreCredits(); }
		Check( m.storeCredits.Count == 0 && m.books.CreditCalls == 30 && Log.Lines.Any( x => x.Contains( "not credited after" ) ), "credit: gives up after 30 tries and logs it" );
		m = Sold( StoreCreditResult.Refused );
		Check( m.storeCredits.Count == 0 && m.books.CreditCalls == 1 && Log.Lines.Any( x => x.Contains( "refused by Business" ) ), "credit: a refusal is logged, not retried" );
	}

	private static void Trading()
	{
		var m = World( mode: DrnStoreMode.Staffed ).Stocked();
		m.pawns[m.buyer.Id].WorldPosition = new( 250, 0, 0 );
		m.pawns[m.clerk.Id].WorldPosition = new( 220, 0, 0 );
		m.Later(); m.StoreTradeOnHost( m.buyer, "Cal", "food.apple" );
		Check( m.storeTrades.Count == 0, "trade: a customer cannot offer" );
		m.Later(); m.StoreTradeOnHost( m.clerk, "nobody", "food.apple" );
		Check( m.Last( m.clerk ) == "say noPlayer", "trade: unknown buyer" );
		m.Later(); m.StoreTradeOnHost( m.clerk, "Bea", "food.apple", Guid.NewGuid() );
		Check( m.storeTrades.ContainsKey( m.buyer.Id ) && m.Last( m.clerk ) == "trade None" && m.openedRows.Contains( "food.apple" )
			&& m.sent[m.buyer.Id].Contains( "opened" ), "trade: the buyer's screen opens with the offered row" );
		var code = m.Quote( m.buyer, "food.apple" );
		m.Confirm( m.buyer, code );
		Check( m.Held( m.buyer ).Inventory.GetValueOrDefault( "food.apple" ) == 1 && m.books.Sales.Count == 1 && m.storeTrades.Count == 0,
			"trade: bought beside the seller, away from the counter; the offer is used up" );
		m.Later(); m.StoreTradeOnHost( m.clerk, "Bea", "food.apple" );
		RealTime.NowDouble += 61;
		m.Quote( m.buyer, "food.apple" );
		Check( m.Last( m.buyer ) == "refused TooFar" && m.storeTrades.Count == 0, "trade: an expired offer sells nothing" );
		m.Later(); m.StoreTradeOnHost( m.clerk, "Bea", "food.apple" );
		m.pawns[m.clerk.Id].WorldPosition = new( 500, 0, 0 );
		m.Quote( m.buyer, "food.apple" );
		Check( m.Last( m.buyer ) == "refused TooFar", "trade: the seller walked off" );
		m.Later(); m.StoreTradeOnHost( m.clerk, "Bea", "food.apple" );
		Check( m.Last( m.clerk ).StartsWith( "say standByBuyer" ), "trade: too far to offer" );
	}

	private static void CarSales()
	{
		var m = World( DrnStoreKind.Car );
		m.Later(); m.OpenStoreOnHost( m.buyer, m.Key );
		Check( m.openedRows.Contains( "drn.hatchback" ), "car dealer: lists the priced car" );
		var code = m.Quote( m.buyer, "drn.hatchback" );
		Check( code != Guid.Empty && m.books.NpcCars.Count == 0, "car quote: nothing charged" );
		m.Confirm( m.buyer, code );
		Check( m.books.NpcCars.Count == 1 && m.books.NpcCars.Values.Single() == m.reviewCost && m.reviewCost == 3125
			&& garage.Keys.SequenceEqual( m.books.NpcCars.Keys ) && m.Last( m.buyer ) == "purchase True None drn.hatchback",
			"car sale: paid once, the car granted by the same receipt" );
		m.Confirm( m.buyer, code );
		Check( m.books.NpcCars.Count == 1 && garage.Count == 1, "car sale: a resent confirm does nothing" );
		garageFull = true;
		m.Quote( m.buyer, "drn.hatchback" );
		Check( m.Last( m.buyer ) == "refused Capacity" && m.books.NpcCars.Count == 1, "car sale: full garage, no charge" );
		garageFull = false;
		code = m.Quote( m.buyer, "drn.hatchback" );
		m.books.CarAnswer = DrnStoreRefusal.Funds;
		m.Confirm( m.buyer, code );
		Check( garage.Count == 1 && m.Last( m.buyer ).StartsWith( "purchase False Funds" ), "car sale: cannot pay, no car" );
		m.books.CarAnswer = DrnStoreRefusal.None;
		code = m.Quote( m.buyer, "drn.hatchback" );
		RealTime.NowDouble += 31;
		m.Confirm( m.buyer, code );
		Check( garage.Count == 1 && m.Last( m.buyer ).StartsWith( "purchase False QuoteExpired" ), "car sale: an old quote" );

		grantFailures = 1;
		m.Confirm( m.buyer, m.Quote( m.buyer, "drn.hatchback" ) );
		Check( garage.Count == 1 && m.storeCarGrants.Count == 1, "car grant: a storage failure is kept" );
		m.Later( 11 ); m.RetryStoreCarGrants();
		Check( garage.Count == 2 && m.storeCarGrants.Count == 0 && m.books.NpcCars.Count == 2, "car grant: the retry delivers without a second charge" );

		m.books.Landed = true; m.books.SaleThrows = 2;
		m.Confirm( m.buyer, m.Quote( m.buyer, "drn.hatchback" ) );
		Check( m.storeCarPayments.Count == 1 && m.books.NpcCars.Count == 3 && garage.Count == 2, "car payment: unknown state is kept, nothing delivered yet" );
		m.Later( 11 ); m.RetryStoreCarPayments();
		Check( m.storeCarPayments.Count == 0 && m.books.NpcCars.Count == 3 && garage.Count == 3, "car payment: confirmed by the same receipt, delivered once" );

		m = World( DrnStoreKind.Car, DrnStoreMode.Staffed );
		m.Stocked( 0 );
		m.Staff( m.clerk, "restock", "drn.hatchback", 1 );
		Check( m.store.Stock.Units( "drn.hatchback" ) == 1 && m.books.Wholesale.Values.Single() == 2500, "car restock" );
		m.Confirm( m.buyer, m.Quote( m.buyer, "drn.hatchback" ) );
		Check( m.books.StaffCars.Count == 1 && m.books.NpcCars.Count == 0 && garage.Count == 1 && m.store.Stock.Units( "drn.hatchback" ) == 0
			&& DrnActivitiesHost.Sales.Count == 1, "staffed car sale: charged, out of stock, granted, counted" );
		m.Quote( m.buyer, "drn.hatchback" );
		Check( m.Last( m.buyer ) == "refused OutOfStock", "staffed car: none left" );
	}

	private static void Shelving()
	{
		var m = World().Stocked();
		m.Scene.Trace.Result = new( true, 100, new GameObject(), Vector3.Up, new( 80, 0, 0 ), false );
		m.Staff( m.buyer, "shelf", "food.apple", 0 );
		Check( m.store.Spec.Shelves is null, "shelf: a customer cannot place one" );
		m.Staff( m.clerk, "shelf", "food.apple", 0 );
		Check( m.store.Spec.Shelves is [{ Product: "food.apple" }], "shelf: staff place one where they look" );
		var shelf = new DrnStoreShelf { ProductId = "food.apple" };
		shelf.GameObject.WorldPosition = new( 80, 0, 0 );
		m.store.Shelves.Add( shelf );
		m.Scene.Trace.Result = new( true, 100, shelf.GameObject, Vector3.Up, new( 80, 0, 0 ), false );
		m.Staff( m.clerk, "unshelf", "", 0 );
		Check( m.store.Spec.Shelves is { Count: 0 }, "shelf: and remove it" );
	}

	// The clerk object is the engine's: here only whether one stands at the counter.
	private GameObject SpawnClerk( StoreSpawn spawn ) => new();
	private int left;
	private void StoreClerkLeave( StoreSpawn spawn ) => left++;

	private static void Handovers()
	{
		var m = World();
		m.storeConfig = m.storeConfig with { GraceSeconds = 60 };
		var site = m.store.Site;
		site.BusinessId = null;
		m.books.IsOwned = false;
		m.Handover( m.store );
		Check( site.BusinessId == "shop.one" && site.Mode == DrnStoreMode.City && site.Markup == 25 && m.store.Clerk.IsValid(),
			"handover: registered; unowned sells by NPC at the city markup" );
		m.books.IsOwned = true;
		m.books.Rate = 40;
		m.Handover( m.store );
		Check( site.Mode == DrnStoreMode.OwnerAway && site.Markup == 40 && m.store.Clerk.IsValid(), "handover: owned and nobody on duty, NPC at the owner's markup" );
		m.books.Answer = DrnStoreMode.Staffed;
		m.Handover( m.store );
		Check( site.Mode == DrnStoreMode.Staffed && m.store.Clerk is null && m.left == 1, "handover: staff on duty, the clerk leaves" );
		m.books.Answer = DrnStoreMode.Grace;
		m.Handover( m.store );
		Check( site.Mode == DrnStoreMode.Grace && m.store.Clerk is null, "handover: grace, nobody at the counter" );
		m.books.Answer = null;
		site.Mode = DrnStoreMode.Staffed;
		m.Handover( m.store );
		m.Later( 30 ); m.Handover( m.store );
		Check( site.Mode == DrnStoreMode.Grace, "handover: without Business's answer the grace period holds" );
		m.Later( 31 ); m.Handover( m.store );
		Check( site.Mode == DrnStoreMode.OwnerAway && m.store.Clerk.IsValid(), "handover: the clerk returns after it" );

		var shelf = new DrnStoreShelf { ProductId = "food.apple" };
		m.store.Shelves.Add( shelf );
		m.LabelShelves( m.store );
		Check( shelf.ProductName == "Apple" && shelf.Price == 140 && shelf.Stock == -1, "shelf label: name and the NPC price" );
	}
}
