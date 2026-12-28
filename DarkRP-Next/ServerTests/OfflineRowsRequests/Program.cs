return GuardedRunner.Run( () =>
{
	var checks = 0;
	var counted = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( "FAILED: " + what );
		checks++;
	}
	void Row( string id ) { Console.WriteLine( $"{id}: {checks - counted} checks" ); counted = checks; }
	const long A = 76561198000000001, B = 76561198000000002, C = 76561198000000003;
	Connection Player( GameManager game, long account, string name )
	{
		var c = new Connection { SteamId = new( account ), DisplayName = name };
		game.Join( c );
		return c;
	}
	void Later() => RealTime.NowDouble += 2;

	// ================================================================ property access: owner only, rechecked at execution
	{
		Connection.All.Clear();
		var game = new GameManager();
		var owner = Player( game, A, "Ann" );
		var friend = Player( game, B, "Bob" );
		game.Name( friend, "Bobby" );
		var lookup = PropertyTitleLookup.Instance = new();
		lookup.Titles["shop"] = new( new( "shop" ), A, 1, new (long, PropertyAction)[0] );
		lookup.Titles["flat"] = new( new( "flat" ), B, 1, new (long, PropertyAction)[] { (C, PropertyAction.Use) } );
		Later();
		Guid List( Connection c ) { Later(); var id = Guid.NewGuid(); game.List( c, id ); return id; }
		DrnPropertyAccessResult Change( Connection c, string property, long account, byte right, bool allow, Guid review, bool wait = true )
		{
			if ( wait ) Later();
			game.Change( c, property, account, right, allow, review );
			var reply = game.AccessChanges[^1];
			Check( reply.To == c && reply.Recipient == c.Id, "the change reply goes to the caller only" );
			return reply.Result;
		}

		var review = List( owner );
		var sent = game.AccessLists[^1];
		var rows = DrnPropertyAccessWire.Unpack( sent.Rows );
		Check( sent.To == owner && sent.Recipient == owner.Id && sent.Status == DrnPropertyAccessStatus.Ok, "the list goes to the caller only" );
		Check( rows.Count == 1 && rows[0].Property == "shop", "only properties the caller owns are listed, never another player's holders" );

		var theirs = List( friend );
		Check( Change( friend, "shop", C, 0, true, theirs ) == DrnPropertyAccessResult.NotOwner && lookup.Writes == 0, "a non-owner cannot grant on someone else's property" );
		Check( Change( owner, "shop", A, 0, true, review ) == DrnPropertyAccessResult.Invalid, "not to yourself" );
		Check( Change( owner, "shop", 12345, 0, true, review ) == DrnPropertyAccessResult.Invalid, "the account must be a SteamID64" );
		Check( Change( owner, "shop", B, 2, true, review ) == DrnPropertyAccessResult.Invalid, "only Use or Lock" );
		Check( Change( owner, "shop", B, 0, true, Guid.NewGuid() ) == DrnPropertyAccessResult.Unconfirmed && lookup.Writes == 0, "a change needs the list the owner reviewed" );
		Check( Change( owner, "shop", C, 0, true, review ) == DrnPropertyAccessResult.RecipientOffline, "a new grant needs the recipient online" );
		friend.Ready = false;
		Check( Change( owner, "shop", B, 0, true, review ) == DrnPropertyAccessResult.RecipientOffline, "and with a ready profile" );
		friend.Ready = true;
		Check( Change( owner, "shop", B, 0, true, review ) == DrnPropertyAccessResult.Done && lookup.Titles["shop"].Grants.Contains( (B, PropertyAction.Use) ), "the owner grants Use" );
		Check( Change( owner, "shop", B, 1, true, review ) == DrnPropertyAccessResult.Done && lookup.Titles["shop"].Grants.Count == 2, "and Lock on the same review" );
		Check( Change( owner, "shop", B, 0, true, review, wait: false ) == DrnPropertyAccessResult.Busy, "changes are paced" );

		review = List( owner );
		var holder = DrnPropertyAccessWire.Unpack( game.AccessLists[^1].Rows )[0].Holders.Single();
		Check( holder is { Account: B, Name: "Bobby", Online: true, Use: true, Lock: true }, "the holder is listed with character name and both rights" );
		// Sold and bought back between the list and the click.
		lookup.Titles["shop"] = lookup.Titles["shop"] with { Revision = 9 };
		var writes = lookup.Writes;
		Check( Change( owner, "shop", B, 0, false, review ) == DrnPropertyAccessResult.Unconfirmed && lookup.Writes == writes, "a title changed since the list is not written" );
		review = List( owner );
		var sold = lookup.Titles["shop"];
		lookup.Titles["shop"] = sold with { Owner = C };
		Check( Change( owner, "shop", B, 0, false, review ) == DrnPropertyAccessResult.NotOwner && lookup.Writes == writes, "ownership is checked again when the change runs" );
		lookup.Titles["shop"] = sold;

		lookup.GrantsOn = false;
		Connection.All.Remove( friend );
		review = List( owner );
		Check( DrnPropertyAccessWire.Unpack( game.AccessLists[^1].Rows )[0].Holders.Single() is { Name: "Offline player", Online: false }, "an offline holder has no name" );
		Check( Change( owner, "shop", B, 0, true, review ) == DrnPropertyAccessResult.GrantsDisabled, "grants can be switched off" );
		Check( Change( owner, "shop", B, 0, false, review ) == DrnPropertyAccessResult.Done && !lookup.Titles["shop"].Grants.Contains( (B, PropertyAction.Use) ), "revoking still works, offline too" );
		lookup.GrantsOn = true;

		RpConfig.Current.Off.Add( "Property" );
		Check( Change( owner, "shop", B, 1, false, review ) == DrnPropertyAccessResult.Unavailable, "Property switched off refuses" );
		RpConfig.Current.Off.Clear();
		Application.IsDedicatedServer = false;
		List( owner );
		Check( game.AccessLists[^1] is { Status: DrnPropertyAccessStatus.Unavailable, Rows: "" }, "nothing is listed off the dedicated host" );
		Application.IsDedicatedServer = true;
		lookup.sharing.ShowAccessList = false;
		List( owner );
		Check( game.AccessLists[^1] is { Status: DrnPropertyAccessStatus.Disabled, Rows: "" }, "the server can hide access lists" );
		Row( "P-40/P-42/U4-11/U5-30 property access" );
	}

	// ================================================================ receipts: only your own, named by the host
	{
		Connection.All.Clear();
		var game = new GameManager();
		var ann = Player( game, A, "Ann" );
		var bob = Player( game, B, "Bob" );
		game.Name( bob, "Bobby" );
		game.Business_( "drn.guns", "Gun Shop" );
		ShopStartup.Instance.List( "drn.apple", 5, "Apple" );
		ProfileJournal.ReceiptActivity Line( int seq, int version, int kind, int cash, int bank, long other = 0, string product = "", string business = "" ) =>
			new( seq, version, kind, cash, bank, other, product, business, 100 + seq );
		game.Journal.Rows[A] = new()
		{
			Line( 9, 0, 0, 0, -50, B ), Line( 8, 0, 1, 20, 0, C ), Line( 7, 2, 0, -5, 0, product: "drn.apple" ),
			Line( 6, 3, 0, 0, -900 ), Line( 5, 7, 1, -30, 0, business: "drn.guns" ), Line( 4, 7, 2, 0, 40, business: "drn.gone" ),
			Line( 3, 7, 4, 0, 0 ), Line( 2, 99, 0, 1, 1 ),
		};
		game.Journal.Rows[B] = new() { Line( 1, 0, 0, 0, 50, A ) };
		(Connection To, Guid Recipient, DrnReceiptsStatus Status, bool More, string Rows) Read( Connection c, int page = 0, bool wait = true )
		{
			if ( wait ) Later();
			game.ReadReceipts( c, page );
			return game.Receipts[^1];
		}
		var mine = Read( ann );
		var list = DrnReceipts.Unpack( mine.Rows );
		Check( mine.To == ann && mine.Recipient == ann.Id && mine.Status == DrnReceiptsStatus.Ok && !mine.More, "the page goes to the caller only" );
		Check( list.Select( r => r.Sequence ).SequenceEqual( new[] { 9, 8, 7, 6, 5, 4 } ), "newest first; empty and unknown rows are left out" );
		Check( list[0] is { Kind: DrnReceiptKind.PaymentSent, Other: "Bobby", BankDelta: -50 }, "a payment names the online receiver" );
		Check( list[1] is { Kind: DrnReceiptKind.CashReceived, Other: "Offline player", CashDelta: 20 }, "cash from an offline player is not named" );
		Check( list[2] is { Kind: DrnReceiptKind.Purchase, Item: "Apple", ItemId: "drn.apple", Other: "City shop" }, "a purchase names the listed product" );
		Check( list[3] is { Kind: DrnReceiptKind.Property, Other: "City" }, "property" );
		Check( list[4] is { Kind: DrnReceiptKind.StorePurchase, Other: "Gun Shop" }, "a store sale names the business" );
		Check( list[5] is { Kind: DrnReceiptKind.BusinessIncome, Other: "A business", BankDelta: 40 }, "money in from a business" );
		var his = DrnReceipts.Unpack( Read( bob ).Rows );
		Check( his.Count == 1 && his[0] is { Sequence: 1, Kind: DrnReceiptKind.PaymentReceived, Other: "Ann" }, "another player reads only their own rows" );
		Check( Read( ann, wait: false ).Status == DrnReceiptsStatus.Ok && Read( ann, wait: false ) is { Status: DrnReceiptsStatus.Busy, Rows: "" }, "one read a second, no rows when busy" );
		game.Journal.Rows[A] = Enumerable.Range( 0, 45 ).Select( i => Line( 45 - i, 3, 0, 0, -1 ) ).ToList();
		Check( Read( ann ) is { More: true } p0 && DrnReceipts.Unpack( p0.Rows ).Count == 20, "20 a page, with an older page" );
		Check( Read( ann, 2 ) is { More: false } p2 && DrnReceipts.Unpack( p2.Rows ).Count == 5, "the last page" );
		Check( DrnReceipts.Unpack( Read( ann, -5 ).Rows )[0].Sequence == 45, "a page number is clamped" );
		ann.Ready = false;
		Check( Read( ann ) is { Status: DrnReceiptsStatus.Unavailable, Rows: "" }, "no ready profile, no rows" );
		ann.Ready = true;
		game.Sessions.exclusiveWrite = true;
		Check( Read( ann ).Status == DrnReceiptsStatus.Unavailable, "not while the journal is being written" );
		Row( "U4-07/P-09/P-42 receipts" );
	}

	// ================================================================ shop quantities: every unit rechecked
	{
		ShopStartup.Instance = new();
		ShopStartup.Instance.List( "drn.apple", 10 );
		ShopStartup.Instance.List( "drn.pistol", 10 );
		GameManager game = null;
		Connection buyer = null;
		void Fresh( long money = 1000, int stack = 10, int room = 100 )
		{
			Connection.All.Clear();
			game = new GameManager();
			buyer = Player( game, A, "Ann" );
			game.Money.All[buyer.Id] = new( A, money, 0, new(), default );
			RpConfig.Current = new();
			PurchaseQuotes.StackMax = stack;
			PurchaseQuotes.RoomLeft = room;
			PurchaseAdmissionRules.Allow = _ => true;
			PurchaseEvents.Published.Clear();
		}
		int Held( string id = "drn.apple" ) => game.Money.All[buyer.Id].Inventory.GetValueOrDefault( id );
		long Funds() => game.Money.All[buyer.Id].Balance;
		(int, int, long) Quoted( string id, int quantity )
		{
			game.Review( buyer, id, quantity );
			var q = game.Quantities[^1];
			Check( q.To == buyer, "the quantity goes to the buyer only" );
			return (q.Quantity, q.Maximum, q.Total);
		}
		Fresh( money: 35 );
		Check( Quoted( "drn.apple", 9 ) == (3, 3, 30L), "clamped to what the buyer can afford" );
		Fresh( stack: 4 );
		Check( Quoted( "drn.apple", 9 ) == (4, 4, 40L), "to the stack limit" );
		Fresh( room: 2 );
		Check( Quoted( "drn.apple", 9 ) == (2, 2, 20L), "to the free room" );
		Fresh();
		Check( Quoted( "drn.pistol", 9 ) == (1, 1, 10L), "a weapon is bought one at a time" );
		Fresh();
		Check( Quoted( "drn.apple", -3 ) == (1, 10, 10L), "never below one" );

		Fresh();
		Quoted( "drn.apple", 3 );
		var message = game.Confirm( buyer );
		Check( Held() == 3 && Funds() == 970 && message.StartsWith( "Bought 3" ), "three units, charged once each" );
		Check( game.Money.Receipts.Distinct().Count() == 3 && PurchaseEvents.Published.Count == 2, "each extra unit has its own receipt and purchase event" );

		void StopsAt( int units, string reason, Action<Connection> change, string what )
		{
			Fresh();
			Quoted( "drn.apple", 5 );
			// Runs after the second unit is written, before the third is checked.
			game.Money.AfterWrite = n => { if ( n == 2 ) change( buyer ); };
			var said = game.Confirm( buyer );
			Check( Held() == units && (reason == "Insufficient" || Funds() == 1000 - units * 10) && said.Contains( $"{units} of 5" ) && said.Contains( reason ), what + ": " + said );
		}
		StopsAt( 2, "session", c => c.IsActive = false, "a buyer who left gets no further units" );
		StopsAt( 2, "settings", _ => RpConfig.Current = new(), "a settings reload stops the buy" );
		StopsAt( 2, "listing", _ => ShopStartup.Instance.List( "drn.apple", 10 ), "a re-approved listing stops the buy" );
		StopsAt( 2, "declined", _ => PurchaseAdmissionRules.Allow = held => false, "an addon refusal stops the buy" );
		StopsAt( 2, "Insufficient", c => game.Money.All[c.Id] = game.Money.All[c.Id] with { Balance = 0 }, "funds are checked again before each unit" );
		Row( "P-40/U4-05 shop quantities" );
	}

	// ================================================================ owned vehicles: one per receipt, survives a restart
	{
		var disk = FileSystem.Data;
		disk.Files.Clear();
		var car = Guid.NewGuid();
		var second = Guid.NewGuid();
		var receipt = Guid.NewGuid();
		var book = new OwnedVehicleBook( A );
		Check( book.Append( OwnedVehicleKind.Grant, car, "drn.sedan", receipt, A, 2 ) == OwnedVehicleResult.Failed, "nothing is written before the journal is loaded" );
		Check( book.Load( out _ ) && book.Cars.Count == 0, "a new account owns nothing" );
		Check( book.Append( OwnedVehicleKind.Grant, car, "drn.sedan", receipt, A, 2 ) == OwnedVehicleResult.Applied, "a sale adds the car" );
		Check( book.Append( OwnedVehicleKind.Grant, car, "drn.sedan", receipt, A, 2 ) == OwnedVehicleResult.Repeated && book.Cars.Count == 1, "a retried receipt adds nothing" );
		Check( book.Append( OwnedVehicleKind.Grant, car, "drn.sedan", Guid.NewGuid(), A, 2 ) == OwnedVehicleResult.Refused, "the same car is not owned twice" );
		Check( book.Append( OwnedVehicleKind.Grant, second, "Bad Model", Guid.NewGuid(), A, 2 ) == OwnedVehicleResult.Refused, "a bad model id is refused" );
		Check( book.Append( OwnedVehicleKind.Grant, second, "drn.van", Guid.NewGuid(), A, 1 ) == OwnedVehicleResult.Full, "the garage limit holds" );
		Check( book.Append( OwnedVehicleKind.Grant, second, "drn.van", Guid.NewGuid(), A, 2 ) == OwnedVehicleResult.Applied, "a second car" );
		var restarted = new OwnedVehicleBook( A );
		Check( restarted.Load( out _ ) && restarted.Cars.Count == 2 && restarted.Cars[car] == "drn.sedan", "both cars return after a restart" );
		var other = new OwnedVehicleBook( B );
		Check( other.Load( out _ ) && other.Cars.Count == 0, "another account does not see them" );
		Check( other.Append( OwnedVehicleKind.Revoke, car, "", Guid.NewGuid(), B, 2 ) == OwnedVehicleResult.Refused, "and cannot take them" );
		Check( restarted.Append( OwnedVehicleKind.Revoke, car, "", Guid.NewGuid(), A, 2 ) == OwnedVehicleResult.Applied, "a removal" );
		var again = new OwnedVehicleBook( A );
		Check( again.Load( out _ ) && again.Cars.Keys.SequenceEqual( new[] { second } ), "stays removed after another restart" );
		disk.FailWrites = true;
		Check( again.Append( OwnedVehicleKind.Grant, Guid.NewGuid(), "drn.van", Guid.NewGuid(), A, 5 ) == OwnedVehicleResult.Failed && !again.Ready && again.Cars.Count == 1, "a failed write adds nothing and closes the book" );
		disk.FailWrites = false;
		disk.Files[disk.Files.Keys.First()] = "{ broken";
		var damaged = new OwnedVehicleBook( A );
		Check( !damaged.Load( out var why ) && !damaged.Ready && why is not null, "an unreadable row leaves the book closed" );
		disk.Files[disk.Files.Keys.First()] = "null";
		Check( !damaged.Load( out why ) && !damaged.Ready && why.Contains( "malformed" ), "a damaged journal is not guessed at" );
		Row( "P-13 owned vehicles" );
	}

	Console.WriteLine( $"OfflineRowsRequests: {checks} checks passed." );
} );
