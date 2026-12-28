using System.Text.RegularExpressions;
using DarkRPNext;

// Stores 902bfb7, fc530ff, 5149efc: the per-map store file (StoreSites.Parse/Write, compiled as it is), the shelf and
// wire details, and the staff commands' order (GameManager.StoreStaff.Server.cs, read as source).
static class SiteChecks
{
	static string Read( string name ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );

	static string Site( string shelves, string kind = "general" ) =>
		$$"""{"Sites":[{"Id":"downtown.general1","Kind":"{{kind}}","Position":[100,200,0],"Yaw":90{{shelves}}}]}""";

	static string Shelf( string product, float x, float y = 200, float z = 0 ) =>
		$$"""{"Product":"{{product}}","Position":[{{x}},{{y}},{{z}}],"Yaw":45}""";

	// B-42: every store phrase the code asks for is in Localization/en, and the rp_store_ commands are declared.
	// P-40: walking away or a full inventory is found again at confirm, before any money moves. Read as source.
	static void RefusedConfirm( Action<bool, string> check )
	{
		var host = Read( "GameManager.Stores.Server.cs" );
		var confirm = host.Split( "private void StoreConfirmOnHost(" ) is { Length: 2 } c ? c[1].Split( "\n\t}" )[0] : "";
		int At( string text ) => confirm.IndexOf( text, StringComparison.Ordinal );
		var debit = At( "Accounts.TryPurchase(" );
		var away = At( "if ( spawn is null ) { Fail( DrnStoreRefusal.TooFar ); return; }" );
		var full = At( "Fail( PurchaseQuotes.CapacityRefusal( quote.Buyer, settings, id ) is not null ? DrnStoreRefusal.Capacity : DrnStoreRefusal.Funds );\n\t\t\treturn;" );
		check( debit > 0 && confirm.LastIndexOf( "Accounts.TryPurchase(", StringComparison.Ordinal ) == debit && At( "NearStore( pawn, offer.Site )" ) is > 0 and var near && near < away && away < debit,
			"P-40 a buyer who walked away is refused TooFar before the one debit" );
		check( At( "if ( PurchaseLimitReason( quote.Buyer, settings, id, offer.Cost ) is not null )" ) is > 0 and var limit && limit < full && full < debit,
			"P-40 a full inventory is refused Capacity before the debit" );
		check( At( "storeOffers.Remove( caller.Id );" ) is > 0 and var spent && spent < debit, "P-40 the offer is spent before the debit, so a resent confirm finds none" );
	}

	static void ShelfAndCounter( Action<bool, string> check )
	{
		var shelf = Read( "DrnStoreShelf.cs" );
		check( shelf.Contains( "new Component.IPressable.Tooltip( name, \"shelves\", Describe( site.Mode, Price, Stock ) )" ) && !shelf.Contains( "TextRenderer" ) && !shelf.Contains( "WorldPanel" ),
			"B-18 the shelf says its price in the look-at prompt and draws no floating label" );
		check( shelf.Contains( "GameManager.RequestStoreOpen( Site );" ) && Read( "DrnStoreSite.cs" ).Contains( "RequestStoreOpen(" )
			&& Read( "GameManager.Stores.cs" ).Contains( "\"rp_store_trade\"" ), "B-17 the counter, the shelf and a staff trade each lead to a purchase" );
	}

	static void NamesAndCommands( Action<bool, string> check )
	{
		var lang = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, string>>( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "lang", "drn_stores.json" ) ) );
		var asked = new System.Collections.Generic.HashSet<string>();
		var before = DarkRPNext.DrnStoreRules.Phrase;
		DarkRPNext.DrnStoreRules.Phrase = key => { asked.Add( key ); return lang.TryGetValue( key, out var text ) ? text : key; };
		foreach ( var method in typeof( DarkRPNext.DrnStoreRules ).GetMethods( System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static ) )
			if ( method.GetParameters() is [var one] && one.ParameterType.IsEnum && method.ReturnType == typeof( string ) )
				foreach ( var value in Enum.GetValues( one.ParameterType ) ) method.Invoke( null, new[] { value } );
		foreach ( var key in System.Text.RegularExpressions.Regex.Matches( string.Concat( Read( "GameManager.StoreStaff.Server.cs" ), Read( "GameManager.StoreTrade.Server.cs" ) ), "(?:note = new\\[\\] { |new\\[\\] { |StoreSay\\( (?:caller|buyer), )\"([A-Za-z]+)\"" ) ) DarkRPNext.DrnStoreRules.Message( ((System.Text.RegularExpressions.Match)key).Groups[1].Value, "1", "2", "3", "4" );
	DarkRPNext.DrnStoreRules.Phrase = before;
		var missing = System.Linq.Enumerable.ToArray( System.Linq.Enumerable.Where( asked, k => !lang.TryGetValue( k, out var text ) || text.Length == 0 ) );
		check( asked.Count >= 20 && missing.Length == 0, $"B-42 every drn.stores reason and kind key asked for is in Localization/en ({asked.Count} asked; missing: {string.Join( ", ", missing )})" );
		var commands = new System.Collections.Generic.HashSet<string>();
		foreach ( System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches( Read( "GameManager.Stores.cs" ), "ConCmd\\( *\"(rp_store_[a-z_]+)\"" ) ) commands.Add( m.Groups[1].Value );
		check( commands.Count >= 10, $"B-42 the rp_store_ commands are declared ({commands.Count})" );
	}

	internal static void Run( Action<bool, string> check )
	{
		ShelfAndCounter( check );
		RefusedConfirm( check );
		NamesAndCommands( check );
		// Wire and reasons.
		check( DrnStoreRules.MaxMarkup == 200 && DrnStoreRules.ValidMarkup( 200 ) && !DrnStoreRules.ValidMarkup( 201 ) && !DrnStoreRules.ValidMarkup( -1 ),
			"markups are whole percents 0-200" );
		check( DrnStoreRules.Unpack( "drn.apple\tApple\t15\t5\t1\n" ) is [{ Stock: -1, Price: 15 }]
			&& DrnStoreRules.Unpack( "drn.apple\tApple\t15\t5\t1\t-2\n" ).Count == 0 && DrnStoreRules.Unpack( "drn.apple\tApple\t15\t5\t1\tx\n" ).Count == 0
			&& DrnStoreRules.Unpack( "drn.apple\tApple\t15\t5\n" ).Count == 0
			&& !DrnStoreRules.Pack( [new DrnStoreRow( "drn.apple", "Apple", 15, 5, 1, -1 )] ).TrimEnd( '\n' ).Contains( "\t-1" ),
			"a five-field row means stock unknown (-1); a bad sixth field drops the row; unknown stock is not written" );
		check( DrnStoreRules.Reason( DrnStoreRefusal.NoStaff ) is { Length: > 10 } staff && staff.EndsWith( '.' )
			&& DrnStoreRules.Reason( DrnStoreRefusal.OutOfStock ) is { Length: > 10 } empty && empty.EndsWith( '.' ) && staff != empty,
			"NoStaff and OutOfStock each have their own English sentence" );

		// Store file.
		const string map = "thieves.rpdowntown3t";
		var all = StoreSites.Default( map ).Sites;
		// B-13 / D-24: a founded store's counter is kept in the same file under its business id, so a restart reads it back.
		var own = new StoreSiteSpec( "biz.b5", DrnStoreKind.General, "Ann Mart", new Vector3( 1, 2, 3 ), 90f, "downtown.shop_1", Array.Empty<string>() );
		var kept = StoreSites.Parse( StoreSites.Write( StoreSites.Default( map ) with { Sites = all.Append( own ).ToArray() } ), map, out var why );
		check( kept?.Sites.SingleOrDefault( x => x.Id == own.Id ) is { Kind: DrnStoreKind.General, Title: "Ann Mart", Group: "downtown.shop_1", Yaw: 90f } read
			&& read.Position == own.Position && kept.Sites.Count == all.Count + 1, $"a founded store's counter survives the store file ({why})" );
		check( all.Count == 7 && all.Select( s => s.Id ).Distinct().Count() == 7 && all.All( s => StoreSites.ValidSiteId( s.Id ) )
			&& all.All( a => all.All( b => a.Id == b.Id || a.Position.Distance( b.Position ) > 300 ) )
			&& all.Count( s => s.Kind == DrnStoreKind.Gun ) == 2 && all.Count( s => s.Kind == DrnStoreKind.General ) == 2
			&& all.Count( s => s.Kind == DrnStoreKind.Armour ) == 1, "downtown has seven built-in stores, apart from each other, two gun, two general, one armour" );
		check( all.Where( s => s.Kind == DrnStoreKind.Car ).ToList() is [{ Id: "downtown.car_1", Group: "", Lot: null, MapCounter: false, Products.Count: 0 }],
			"the one car dealer is a desk without a lot or a property group, selling every priced car" );
		check( all.Where( s => s.Group != "" ).Select( s => (s.Id, s.Group) ).SequenceEqual( new[] { ("downtown.gun_1", "downtown.trade_door086"),
			("downtown.hardware_1", "downtown.trade_pair008"), ("downtown.general_1", "downtown.trade_pair015"),
			("downtown.armour_1", "downtown.trade_singlesite161"), ("downtown.general_2", "downtown.trade_door020"), ("downtown.gun_2", "downtown.bldg_p410") } ),
			"every built-in shop belongs to its building's property group; the car desk has none" );
		var hardware = all.Single( s => s.Id == "downtown.hardware_1" );
		check( hardware.MapCounter && hardware.Yaw == 180f && hardware.Position == new Vector3( -1932, 24, 0 )
			&& hardware.Position.x + StoreSites.ClerkBehind == -1912f,
			"Parker uses the long map counter with its clerk on the clear staff side facing west" );
		var site = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "DrnStoreSite.cs" ) );
		check( site.Contains( $"public const string DefaultCounterModel = \"{DrnStoreSite.DefaultCounterModel}\";" ),
			"the counter model stand-in matches DrnStoreSite.cs" );
		var empty12 = string.Join( ",", Enumerable.Range( 0, 12 ).Select( i => Shelf( "drn.apple", 100 + i * 10 ) ) );
		var twelve = StoreSites.Parse( Site( $",\"Shelves\":[{empty12}]" ), map, out var error );
		check( twelve?.Sites is [{ Shelves.Count: 12 }] && error is null && StoreSites.MaxShelves == 12, "up to 12 shelves per store" );
		var thirteen = string.Join( ",", Enumerable.Range( 0, 13 ).Select( i => Shelf( "drn.apple", 100 + i * 10 ) ) );
		check( StoreSites.Parse( Site( $",\"Shelves\":[{thirteen}]" ), map, out error ) is null && error is not null && error.Contains( "Shelves" ),
			"a thirteenth shelf refuses the file and says why" );
		check( StoreSites.Parse( Site( $",\"Shelves\":[{Shelf( "drn.apple", 700 )}]" ), map, out _ ) is { Sites: [{ Shelves: [{ Product: "drn.apple" }] }] }
			&& StoreSites.Parse( Site( $",\"Shelves\":[{Shelf( "drn.apple", 100, 200, 600 )}]" ), map, out _ ) is not null
			&& StoreSites.Parse( Site( $",\"Shelves\":[{Shelf( "drn.apple", 701 )}]" ), map, out _ ) is null
			&& StoreSites.Parse( Site( $",\"Shelves\":[{Shelf( "drn.apple", 100, 200, 600.5f )}]" ), map, out _ ) is null
			&& DrnStoreRules.StaffServeDistance == 600,
			"a shelf stands within 600 units of the counter (inclusive), in any direction" );
		check( StoreSites.Parse( Site( ",\"Shelves\":{}" ), map, out _ ) is null && StoreSites.Parse( Site( ",\"Shelves\":\"drn.apple\"" ), map, out _ ) is null
			&& StoreSites.Parse( Site( $",\"Shelves\":[{Shelf( "Apple", 100 )}]" ), map, out _ ) is null
			&& StoreSites.Parse( Site( ",\"Shelves\":[{\"Product\":\"drn.apple\",\"Position\":[1,2]}]" ), map, out _ ) is null
			&& StoreSites.Parse( Site( ",\"Shelves\":[]" ), map, out _ ) is { Sites: [{ Shelves.Count: 0 }] },
			"Shelves must be an array of objects with a valid product and a three-part position" );
		check( StoreSites.Parse( "{\"StaffMaxMarkup\":0}", map, out _ )?.StaffMaxMarkup == 0
			&& StoreSites.Parse( "{\"StaffMaxMarkup\":200}", map, out _ )?.StaffMaxMarkup == 200
			&& StoreSites.Parse( "{\"StaffMaxMarkup\":201}", map, out error ) is null && error.Contains( "StaffMaxMarkup" )
			&& StoreSites.Parse( "{\"StaffMaxMarkup\":-1}", map, out _ ) is null
			&& StoreSites.Parse( "{}", map, out _ )?.StaffMaxMarkup == DrnStoreRules.DefaultStaffMaxMarkup,
			"StaffMaxMarkup is 0-200, default 100" );
		var written = StoreSites.Parse( Site( $",\"Group\":\"downtown.shop1\",\"Products\":[\"drn.apple\",\"drn.pear\"],\"Shelves\":[{Shelf( "drn.apple", 150.26f )},{Shelf( "drn.pear", 90, 210, 5 )}]" )
			.Replace( "{\"Sites\"", "{\"StaffMaxMarkup\":150,\"GraceSeconds\":30,\"Sites\"" ), map, out error );
		var again = written is null ? null : StoreSites.Parse( StoreSites.Write( written ), map, out _ );
		check( written is not null && again is { StaffMaxMarkup: 150, GraceSeconds: 30, Sites: [{ Group: "downtown.shop1", Products.Count: 2, Shelves.Count: 2 }] }
			&& again.Sites[0].Shelves[0] == new StoreShelfSpec( "drn.apple", new Vector3( 150.3f, 200, 0 ), 45 )
			&& again.Sites[0].Shelves[1] == written.Sites[0].Shelves[1] && StoreSites.Write( again ) == StoreSites.Write( written ),
			"Write then Parse keeps sites with their shelves (positions to one decimal)" );

		// Staff commands: Business decides first; restock pays wholesale before the stock row, with one receipt.
		var staffSource = Read( "GameManager.StoreStaff.Server.cs" );
		var commands = staffSource.Split( "private void StoreStaffOnHost(" ) is { Length: 2 } c ? c[1].Split( "\n\t}" )[0] : "";
		foreach ( var (action, rule, act) in new[] {
			("restock", "s.CanStock( id, caller )", "StoreRestock( caller, spawn, staff, productId, amount );"),
			("price", "s.CanPrice( id, caller )", "StoreSetPrice( caller, spawn, productId, amount );"),
			("shelf", "s.CanStock( id, caller )", "StorePlaceShelf( caller, pawn, spawn, productId );"),
			("unshelf", "s.CanStock( id, caller )", "StoreRemoveShelf( caller, pawn, spawn );") } )
			check( Regex.IsMatch( commands, $"case \"{action}\":\\s*if \\( !Allowed\\( s => {Regex.Escape( rule )} \\) \\) \\{{ NoStorePermission\\( caller \\); return; \\}}\\s*{Regex.Escape( act )}" ),
				$"rp_store_{action}: Business's {rule.Split( '(' )[0].Trim()[2..]} is asked before anything happens" );
		check( Regex.IsMatch( commands, @"case ""stock"":\s*if \( !Allowed\( s => s\.CanStock\( id, caller \) \) && !Allowed\( s => s\.CanPrice\( id, caller \) \) \)" )
			&& Regex.IsMatch( commands, @"catch \( Exception error \)\s*\{\s*Log\.Error\( error \);\s*return false;" ),
			"rp_store_stock needs stock or price rights; a Business exception counts as no" );
		var restock = staffSource.Split( "private DrnStoreRefusal StoreRestockCore(" ) is { Length: 2 } r ? r[1].Split( "\n\t}" )[0] : "";
		var pay = restock.IndexOf( "paid = staff.PayWholesale( spawn.Site.BusinessId, caller, (int)total, receipt );", StringComparison.Ordinal );
		var refuse = restock.IndexOf( "return DrnStoreRefusal.BusinessFunds;", StringComparison.Ordinal );
		// 94c502a (U4-09): Shop products may travel as a courier shipment; units on order count against the cap, the fee is
		// charged with the wholesale under the same receipt, and the Ordered row (or, when Services refuses, the Restock row)
		// is written only after payment.
		var ordered = restock.IndexOf( "spawn.Stock.Append( StoreStockKind.Ordered, productId, units, item.Base, receipt, caller.SteamId.Value );", StringComparison.Ordinal );
		var row = restock.IndexOf( "spawn.Stock.Append( StoreStockKind.Restock, productId, units, item.Base, receipt, caller.SteamId.Value );", StringComparison.Ordinal );
		check( pay > 0 && refuse > pay && ordered > refuse && row > ordered && restock.Contains( "var receipt = Guid.NewGuid();" )
			&& System.Text.RegularExpressions.Regex.IsMatch( restock, @"units is < 1 or > StoreMaxRestock\s*\|\| spawn\.Stock\.Units\( productId \) \+ \(long\)spawn\.Stock\.OnOrder\( productId \) \+ units > StoreStock\.MaxUnits" )
			&& restock.Contains( "var fee = spawn.Spec.Kind == DrnStoreKind.Car || !StoreCanShip( spawn ) ? null : StoreShippingFee( units );" )
			&& restock.Contains( "var total = (long)item.Base * units + (fee ?? 0);" ),
			"restock checks the bounds (stock plus on order), pays wholesale at base price plus shipping only when Services will take the shipment (28caaf0), refuses if unpaid, then journals the order or the units by the same receipt" );
		var price = staffSource.Split( "private DrnStoreRefusal StorePriceCore(" ) is { Length: 2 } p ? p[1].Split( "\n\t}" )[0] : "";
		check( Regex.IsMatch( price, @"var ceiling = StaffPriceCeiling\( item\.Base \) \?\? item\.Base;\s*if \( price < item\.Base \|\| price > ceiling \)" )
			&& price.IndexOf( "price > ceiling", StringComparison.Ordinal ) < price.IndexOf( "StoreStockKind.Price", StringComparison.Ordinal ),
			"a staff price outside [base, base + StaffMaxMarkup%] is refused before anything is written" );
	}
}
