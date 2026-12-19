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

	internal static void Run( Action<bool, string> check )
	{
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
