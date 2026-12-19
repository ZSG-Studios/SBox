using System.Text.RegularExpressions;
using DarkRPNext;

// Stores 8458493: structured staff stock for the store screen and the business manager. RequestStoreStock / Restock /
// Price by business id, answered by StoreStockReply (rows) or StoreStaffResult (refusal or None). The wire is compiled as
// it is; the host and client paths need the engine and are read as source.
static class StockRpcChecks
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
		Wire( check );
		Client( check );
		Host( check );
	}

	static void Wire( Action<bool, string> check )
	{
		string Row( params object[] f ) => string.Join( '\t', f ) + "\n";
		var good = Row( "drn.apple", "Apple", 10, 15, 20, 3 );
		check( DrnStoreRules.UnpackStock( good ) is [{ ProductId: "drn.apple", BasePrice: 10, Price: 15, MaxPrice: 20, Stock: 3 }], "stock wire: a good row reads back" );
		foreach ( var (bad, why) in new[] {
			(Row( "Bad Id", "A", 10, 15, 20, 3 ), "invalid product id"),
			(Row( "drn.a", "A", 0, 0, 0, 0 ), "base 0"),
			(Row( "drn.a", "A", 10, 9, 20, 3 ), "price under base"),
			(Row( "drn.a", "A", 10, 15, 14, 3 ), "max under price"),
			(Row( "drn.a", "A", 10, 15, 20, -1 ), "negative stock"),
			(Row( "drn.a", "A", 10, 15, 20 ), "five fields"),
			(Row( "drn.a", "A", 10, 15, 20, 3, 9 ), "seven fields"),
			(Row( "drn.a", new string( 'n', 65 ), 10, 15, 20, 3 ), "name over 64"),
			(Row( "drn.a", "A", "x", 15, 20, 3 ), "not a number") } )
			check( DrnStoreRules.UnpackStock( good + bad ).Count == 1, $"stock wire drops a malformed row ({why}) and keeps the good one" );
		check( DrnStoreRules.UnpackStock( null ).Count == 0 && DrnStoreRules.UnpackStock( "" ).Count == 0
			&& DrnStoreRules.UnpackStock( good + new string( 'x', 16384 ) ).Count == 0, "stock wire: nothing from null, empty or over 16 KB" );
		var many = Enumerable.Range( 0, 60 ).Select( i => new DrnStoreStockRow( $"drn.p{i}", "P", 1, 1, 2, i ) ).ToArray();
		check( DrnStoreRules.UnpackStock( DrnStoreRules.PackStock( many ) ).Count == DrnStoreRules.MaxRows && DrnStoreRules.MaxRows == 48,
			"stock wire carries at most 48 rows" );
		var longName = DrnStoreRules.UnpackStock( DrnStoreRules.PackStock( [new DrnStoreStockRow( "drn.a", new string( 'n', 80 ) + "\r\n", 1, 1, 1, 0 )] ) );
		check( longName is [{ Name.Length: 64 }], "a long name is cut to 64 on the way out, so the row still reads" );
		check( DrnStoreRules.LastRefusal == DrnStoreRefusal.NoBuyer && Enum.GetValues<DrnStoreRefusal>().Max() == DrnStoreRefusal.NoBuyer,
			"LastRefusal is the highest refusal (anything above reads as Unavailable)" );
		check( DrnStoreRules.Reason( DrnStoreRefusal.OutOfBounds ).Length > 0 && DrnStoreRules.Reason( DrnStoreRefusal.BusinessFunds ).Length > 0
			&& DrnStoreRules.Reason( DrnStoreRefusal.OutOfBounds ) != DrnStoreRules.Reason( DrnStoreRefusal.BusinessFunds ),
			"OutOfBounds and BusinessFunds each have their own sentence" );
	}

	static void Client( Action<bool, string> check )
	{
		var shared = Read( "GameManager.Stores.cs" );
		check( Regex.IsMatch( shared, @"#if !SERVER\s*/// <summary>[^\n]*\n\s*internal static event Action<Guid, string, IReadOnlyList<DrnStoreStockRow>> StoreStockReply;[\s\S]*?internal static event Action<Guid, DrnStoreRefusal, string> StoreStaffResult;\s*#endif" ),
			"StoreStockReply and StoreStaffResult are client-only events" );
		check( Body( shared, "internal static void RequestStoreStock(" ).Contains( "request != Guid.Empty && StoreBusinessId( business )" )
			&& Body( shared, "internal static void RequestStoreRestock(" ).Contains( "request != Guid.Empty && StoreBusinessId( business ) && AddonMetadata.ValidId( productId ) && units > 0" )
			&& Body( shared, "internal static void RequestStorePrice(" ).Contains( "request != Guid.Empty && StoreBusinessId( business ) && AddonMetadata.ValidId( productId ) && price > 0" ),
			"the client asks only with a request id, a business id and (for changes) a valid product and a positive amount" );
		check( shared.Contains( "private static bool StoreBusinessId( string id ) => id is { Length: > 0 and <= 96 } && !id.Any( char.IsWhiteSpace );" ),
			"business ids: 1-96 characters, no white space" );
		var list = Body( shared, "private void RequestStoreStockList(" );
		var change = Body( shared, "private void RequestStoreStockChange(" );
		check( Regex.IsMatch( shared, @"\[Rpc\.Host\]\s*private void RequestStoreStockList\(" ) && Regex.IsMatch( shared, @"\[Rpc\.Host\]\s*private void RequestStoreStockChange\(" ),
			"both requests are host RPCs" );
		check( InOrder( list, "if ( request == Guid.Empty || !StoreBusinessId( business ) ) return;", "#if SERVER", "StoreStockListOnHost( Rpc.Caller, business, request );", "#else", "DevStoreStockList( Rpc.Caller, business, request );" ),
			"stock list: checked again on the host, then the dedicated path with Rpc.Caller (the dev path only off SERVER)" );
		check( InOrder( change, "if ( action is not (\"restock\" or \"price\") || request == Guid.Empty || !StoreBusinessId( business )", "|| !AddonMetadata.ValidId( productId ) ) return;",
				"#if SERVER", "StoreStockChangeOnHost( Rpc.Caller, action, business, productId, amount, request );", "#else", "DevStoreStockChange( Rpc.Caller," ),
			"stock change: only restock or price, re-checked on the host, then Rpc.Caller" );
		var reply = Body( shared, "private void ReceiveStoreStock(" );
		var result = Body( shared, "private void ReceiveStoreStaffResult(" );
		check( Regex.IsMatch( shared, @"\[Rpc\.Broadcast\( NetFlags\.HostOnly \)\]\s*private void ReceiveStoreStock\(" )
			&& Regex.IsMatch( shared, @"\[Rpc\.Broadcast\( NetFlags\.HostOnly \)\]\s*private void ReceiveStoreStaffResult\(" ), "replies come only from the host" );
		check( reply.Contains( "if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty || !StoreBusinessId( business ) ) return;" )
			&& reply.Contains( "DrnStoreRules.UnpackStock( rows )" ), "a stock reply is read only by its recipient, through UnpackStock" );
		check( result.Contains( "if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;" )
			&& result.Contains( "refusal <= (byte)DrnStoreRules.LastRefusal ? (DrnStoreRefusal)refusal : DrnStoreRefusal.Unavailable" )
			&& result.Contains( "AddonMetadata.ValidId( productId ) ? productId : \"\"" ), "a result is read only by its recipient; an unknown refusal reads as Unavailable" );
		check( Regex.IsMatch( shared, @"#if !SERVER\s*partial void DevStoreStockList\([^\n]*\n\s*partial void DevStoreStockChange\([^\n]*\n#endif" ),
			"the dev answers are declared only off SERVER" );
	}

	static void Host( Action<bool, string> check )
	{
		var staff = Read( "GameManager.StoreStaff.Server.cs" );
		var forBusiness = Body( staff, "private StoreSpawn StoreForBusiness(" );
		check( InOrder( forBusiness, "refusal = StoreActor( caller, out _, out _, out _ );", "if ( refusal == DrnStoreRefusal.NotAlive ) refusal = DrnStoreRefusal.None;",
				"x.Site.BusinessId == business", "refusal = DrnStoreRefusal.Unavailable;", "else if ( spawn.Stock is not { Ready: true } ) refusal = DrnStoreRefusal.Unavailable;" )
			&& !forBusiness.Contains( "StaffServeDistance" ),
			"the store is found by business id for the caller's ready session (no counter range, dead is fine); unread stock is Unavailable" );
		var list = Body( staff, "private void StoreStockListOnHost(" );
		check( InOrder( list, "StoreForBusiness( caller, business, out var staff, out var refusal );", "s.CanStock( business, caller )", "s.CanPrice( business, caller )",
				"refusal = DrnStoreRefusal.NoPermission;", "SendStoreStaffResult( caller, request, refusal, \"\" ); return;",
				"using ( Rpc.FilterInclude( caller ) ) ReceiveStoreStock( caller.Id, request, business, DrnStoreRules.PackStock( StoreStockRows( spawn ) ) );" ),
			"stock list: Stock or Prices permission, else NoPermission; rows go only to the caller" );
		var change = Body( staff, "private void StoreStockChangeOnHost(" );
		check( InOrder( change, "StoreForBusiness( caller, business, out var staff, out var refusal );",
				"action == \"restock\" ? s.CanStock( business, caller ) : s.CanPrice( business, caller )", "refusal = DrnStoreRefusal.NoPermission;",
				"if ( refusal == DrnStoreRefusal.None )", "StoreRestockCore( caller, spawn, staff, productId, amount, out _ )",
				"StorePriceCore( caller, spawn, productId, amount, out _ );", "SendStoreStaffResult( caller, request, refusal, productId );" ),
			"stock change: restock needs Stock, price needs Prices, checked before the shared core; one result to the caller" );
		var send = Body( staff, "private void SendStoreStaffResult(" );
		check( send.Contains( "if ( refusal == DrnStoreRefusal.Busy || caller is null || !Connection.All.Contains( caller ) ) return;" )
			&& send.Contains( "using ( Rpc.FilterInclude( caller ) ) ReceiveStoreStaffResult(" ), "a paced (Busy) request gets no answer; results go only to the caller" );
		var check1 = Body( staff, "private bool StoreStaffCheck(" );
		check( check1.Contains( "try { return check( staff ); }" ) && check1.Contains( "return false;" ), "a Business permission check that throws refuses" );

		var restock = Body( staff, "private DrnStoreRefusal StoreRestockCore(" );
		check( InOrder( restock, "if ( spawn.Stock is not { Ready: true } ) return DrnStoreRefusal.Unavailable;", "return DrnStoreRefusal.NotListed;",
				"if ( units is < 1 or > StoreMaxRestock", "+ units > StoreStock.MaxUnits )", "return DrnStoreRefusal.OutOfBounds;",
				"if ( total > int.MaxValue ) return DrnStoreRefusal.OutOfBounds;", "var receipt = Guid.NewGuid();",
				"paid = staff.PayWholesale( spawn.Site.BusinessId, caller, (int)total, receipt );", "if ( !paid )", "return DrnStoreRefusal.BusinessFunds;",
				"spawn.Stock.Append( StoreStockKind.Restock, productId, units, item.Base, receipt, caller.SteamId.Value );" )
			&& staff.Contains( "private const int StoreMaxRestock = 500;" ),
			"restock: ready stock, listed product, 1-500 units within the cap (stock + on order), then wholesale paid, then the row by the same receipt" );
		var pay = restock.IndexOf( "staff.PayWholesale(", StringComparison.Ordinal );
		check( pay > 0 && restock.IndexOf( "spawn.Stock.Append(", StringComparison.Ordinal ) > pay
			&& Regex.IsMatch( restock, @"catch \( Exception error \)\s*\{\s*Log\.Error\( error \);\s*paid = false;" ),
			"no stock row before the business has paid; a throwing payment counts as not paid" );
		var price = Body( staff, "private DrnStoreRefusal StorePriceCore(" );
		check( InOrder( price, "if ( spawn.Stock is not { Ready: true } ) return DrnStoreRefusal.Unavailable;", "return DrnStoreRefusal.NotListed;",
				"var ceiling = StaffPriceCeiling( item.Base ) ?? item.Base;", "if ( price < item.Base || price > ceiling )", "return DrnStoreRefusal.OutOfBounds;",
				"spawn.Stock.Append( StoreStockKind.Price, productId, 0, price," ),
			"price: base to the staff ceiling, checked before the price row" );
		check( Body( staff, "private void StoreRestock(" ).Contains( "StoreRestockCore( caller, spawn, staff, productId, units, out var text );" )
			&& Body( staff, "private void StoreSetPrice(" ).Contains( "StorePriceCore( caller, spawn, productId, price, out var text );" ),
			"rp_store_restock and rp_store_price share the same cores as the structured requests" );
		var rows = Body( staff, "private List<DrnStoreStockRow> StoreStockRows(" );
		check( rows.Contains( "var price = Math.Clamp( stock.StaffPrice( id ) ?? DrnStoreRules.Price( basePrice, spawn.Site.Markup ) ?? basePrice, basePrice, max );" )
			&& rows.Contains( "if ( rows.Count == DrnStoreRules.MaxRows ) break;" ), "stock rows: price clamped to base..ceiling (so the wire accepts it), at most MaxRows" );
	}
}
