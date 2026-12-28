// Every call below enters the game's own request and receive members.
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

	private bool Sent( string what, Action act )
	{
		asked.Clear();
		act();
		return what is null ? asked.Count == 0 : asked.Count == 1 && asked[0] == what;
	}

	public static int RunChecks()
	{
		var m = new GameManager();
		Current = m;
		Game.ActiveScene = m.Scene;
		var me = new Connection();
		Connection.Local = me;
		Connection.All.Add( me );
		var id = Guid.NewGuid();
		var longName = new string( 'x', 65 );

		// Requests: what leaves the client.
		Check( m.Sent( "open", () => RequestStoreOpen( id ) ) && m.Sent( null, () => RequestStoreOpen( Guid.Empty ) ), "open names a site" );
		Check( m.Sent( "quote food.apple", () => RequestStoreReview( id, "food.apple", id ) )
			&& m.Sent( null, () => RequestStoreReview( id, "Bad Id", id ) ) && m.Sent( null, () => RequestStoreReview( id, "food.apple", Guid.Empty ) )
			&& m.Sent( null, () => RequestStoreReview( Guid.Empty, "food.apple", id ) ), "a quote needs a site, a product and a request id" );
		Check( m.Sent( "confirm", () => ConfirmStorePurchase( id ) ) && m.Sent( null, () => ConfirmStorePurchase( Guid.Empty ) )
			&& m.Sent( "cancel", () => CancelStoreReview( id ) ) && m.Sent( null, () => CancelStoreReview( Guid.Empty ) ), "confirm and cancel need a code" );
		Check( m.Sent( "edit add", () => StoreAdd( "gun", "test.guns" ) ) && m.Sent( "edit remove", () => StoreRemove( "test.guns" ) )
			&& m.Sent( "edit list", StoreList ) && m.Sent( "edit reload", StoreReload ), "staff editing commands" );
		Check( m.Sent( null, () => StoreAdd( "gun", "test.guns", longName ) ) && m.Sent( null, () => StoreRemove( new string( 'x', 66 ) ) ), "oversized edit text stays" );
		Check( m.Sent( "staff stock  0", StoreStockCommand ) && m.Sent( "staff restock food.apple 5", () => StoreRestockCommand( "food.apple", 5 ) )
			&& m.Sent( "staff price food.apple 120", () => StorePriceCommand( "food.apple", 120 ) ) && m.Sent( "staff shelf food.apple 0", () => StoreShelfCommand( "food.apple" ) )
			&& m.Sent( "staff unshelf  0", StoreUnshelfCommand ) && m.Sent( null, () => StoreShelfCommand( "" ) ), "store staff commands" );
		Check( m.Sent( "trade food.apple", () => StoreTradeCommand( "Sam", "food.apple" ) ) && m.Sent( null, () => StoreTradeCommand( "", "food.apple" ) )
			&& m.Sent( "trade food.apple", () => RequestStoreTrade( "Sam", "food.apple", id ) ) && m.Sent( null, () => RequestStoreTrade( longName, "food.apple", id ) )
			&& m.Sent( null, () => RequestStoreTrade( "Sam", "food.apple", Guid.Empty ) ), "sale by trade" );
		Check( m.Sent( "list biz.one", () => RequestStoreStock( "biz.one", id ) ) && m.Sent( null, () => RequestStoreStock( "two words", id ) )
			&& m.Sent( "restock food.apple 3", () => RequestStoreRestock( "biz.one", "food.apple", 3, id ) ) && m.Sent( null, () => RequestStoreRestock( "biz.one", "food.apple", 0, id ) )
			&& m.Sent( "price food.apple 9", () => RequestStorePrice( "biz.one", "food.apple", 9, id ) ) && m.Sent( null, () => RequestStorePrice( "biz.one", "food.apple", -1, id ) ), "stock screen requests" );

		// Receives: what reaches the screens.
		var opened = new List<DrnStoreSnapshot>();
		var refused = new List<DrnStoreRefusal>();
		var reviews = new List<(string, int)>();
		var bought = new List<(bool, DrnStoreRefusal, string)>();
		var stock = new List<(string, int)>();
		var staff = new List<(DrnStoreRefusal, string)>();
		var trades = new List<(DrnStoreRefusal, string, string)>();
		StoreOpened += s => opened.Add( s );
		StoreRefused += ( _, why ) => refused.Add( why );
		StoreReviewReply += ( _, p, cost, _ ) => reviews.Add( (p, cost) );
		StorePurchaseResult += ( _, ok, why, p ) => bought.Add( (ok, why, p) );
		StoreStockReply += ( _, b, rows ) => stock.Add( (b, rows.Count) );
		StoreStaffResult += ( _, why, p ) => staff.Add( (why, p) );
		StoreTradeResult += ( _, why, p, who ) => trades.Add( (why, p, who) );

		var rows = DrnStoreRules.Pack( new[] { new DrnStoreRow( "food.apple", "Apple", 125, 5, 1, 3 ) } );
		m.ReceiveStoreOpened( me.Id, id, "Corner", (byte)DrnStoreKind.General, (byte)DrnStoreMode.Staffed, 40, rows );
		Check( opened is [{ Title: "Corner", Markup: 40, Mode: DrnStoreMode.Staffed } snap] && snap.Site == id && snap.Rows.Single() is { ProductId: "food.apple", Price: 125, Stock: 3 }, "the store screen gets its rows" );
		m.ReceiveStoreOpened( me.Id, id, new string( 't', 65 ), (byte)DrnStoreKind.Gun, 0, 500, "junk" );
		Check( opened.Count == 2 && opened[1].Title == DrnStoreRules.KindName( DrnStoreKind.Gun ) && opened[1].Markup == DrnStoreRules.MaxMarkup && opened[1].Rows.Count == 0, "bad title, markup and rows are bounded" );
		m.ReceiveStoreOpened( me.Id, id, "x", 200, 0, 0, rows );
		m.ReceiveStoreOpened( me.Id, id, "x", 0, 200, 0, rows );
		m.ReceiveStoreOpened( me.Id, Guid.Empty, "x", 0, 0, 0, rows );
		Check( opened.Count == 2, "an unknown kind, mode or site is dropped" );

		m.ReceiveStoreRefusal( me.Id, id, (byte)DrnStoreRefusal.TooFar );
		m.ReceiveStoreRefusal( me.Id, id, 250 );
		m.ReceiveStoreRefusal( me.Id, Guid.Empty, 1 );
		Check( refused is [DrnStoreRefusal.TooFar, DrnStoreRefusal.Unavailable], "refusals, unknown ones read as unavailable" );
		m.ReceiveStoreReview( me.Id, id, "food.apple", 125, id );
		m.ReceiveStoreReview( me.Id, id, "food.apple", 0, id );
		m.ReceiveStoreReview( me.Id, id, "Bad Id", 5, id );
		m.ReceiveStoreReview( me.Id, id, "food.apple", 5, Guid.Empty );
		Check( reviews is [("food.apple", 125)], "a review needs a price, product and code" );
		m.ReceiveStorePurchase( me.Id, id, true, 0, "food.apple" );
		m.ReceiveStorePurchase( me.Id, id, false, 250, "Bad Id" );
		m.ReceiveStorePurchase( me.Id, Guid.Empty, true, 0, "food.apple" );
		Check( bought is [(true, DrnStoreRefusal.None, "food.apple"), (false, DrnStoreRefusal.Unavailable, "")], "purchase outcomes" );

		var packed = DrnStoreRules.PackStock( new[] { new DrnStoreStockRow( "food.apple", "Apple", 100, 120, 150, 4 ) } );
		m.ReceiveStoreStock( me.Id, id, "biz.one", packed );
		m.ReceiveStoreStock( me.Id, id, "two words", packed );
		m.ReceiveStoreStock( me.Id, Guid.Empty, "biz.one", packed );
		Check( stock is [("biz.one", 1)], "the stock screen" );
		m.ReceiveStoreStaffResult( me.Id, id, 0, "food.apple" );
		m.ReceiveStoreStaffResult( me.Id, id, 250, "Bad Id" );
		Check( staff is [(DrnStoreRefusal.None, "food.apple"), (DrnStoreRefusal.Unavailable, "")], "restock and price outcomes" );
		m.ReceiveStoreTradeResult( me.Id, id, 0, "food.apple", "Sam" );
		m.ReceiveStoreTradeResult( me.Id, id, 250, "Bad Id", longName );
		Check( trades is [(DrnStoreRefusal.None, "food.apple", "Sam"), (DrnStoreRefusal.Unavailable, "", "")], "trade outcomes" );
		m.ReceiveStoreMessage( me.Id, id, "> ", new[] { "noPermission" } );
		m.ReceiveStoreMessage( me.Id, id, null, new string[0] );
		m.ReceiveStoreMessage( me.Id, id, null, null );
		m.ReceiveStoreMessage( me.Id, id, null, new string[6] );
		Check( m.privateReplies is { Texts: [var text] } && text == "> " + DrnStoreRules.Message( "noPermission" ) && m.localTicket == id, "a worded private reply with its ticket" );

		// Nothing for someone else, a dedicated server, an editor or destroyed scene, or an old manager.
		int Total() => opened.Count + refused.Count + reviews.Count + bought.Count + stock.Count + staff.Count + trades.Count + m.privateReplies.Texts.Count;
		void All( Guid to )
		{
			m.ReceiveStoreOpened( to, id, "x", 0, 0, 0, rows );
			m.ReceiveStoreRefusal( to, id, 1 );
			m.ReceiveStoreReview( to, id, "food.apple", 1, id );
			m.ReceiveStorePurchase( to, id, true, 0, "food.apple" );
			m.ReceiveStoreStock( to, id, "biz.one", packed );
			m.ReceiveStoreStaffResult( to, id, 0, "food.apple" );
			m.ReceiveStoreTradeResult( to, id, 0, "food.apple", "Sam" );
			m.ReceiveStoreMessage( to, id, null, new[] { "noPermission" } );
		}
		var before = Total();
		All( Guid.NewGuid() );
		Check( Total() == before, "not for another player" );
		Application.IsDedicatedServer = true; All( me.Id ); Application.IsDedicatedServer = false;
		m.Scene.IsEditor = true; All( me.Id ); m.Scene.IsEditor = false;
		m.Scene.IsDestroyed = true; All( me.Id ); m.Scene.IsDestroyed = false;
		me.IsActive = false; All( me.Id ); me.IsActive = true;
		Current = new GameManager(); All( me.Id ); Current = m;
		Check( Total() == before, "not on a server, in an editor or old scene, or after leaving" );
		All( me.Id );
		Check( Total() == before + 8, "and all eight arrive otherwise" );

		Console.WriteLine( failures == 0 ? $"CommerceStoreClient passed {count} checks" : $"{failures} of {count} checks FAILED" );
		return failures == 0 ? 0 : 1;
	}
}
