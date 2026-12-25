using DarkRPNext;

// Round 2: the faults the round 1 report left alone. The pure parts are run; the two host lines are pinned as source.
static class RoundTwoChecks
{
	internal static void Run( BusinessRecord rec, string host, Action<bool, string> check )
	{
		var away = new BusinessAbsence();
		check( !away.Gone( "a", 1, true, 100, 300 ) && !away.Gone( "a", 1, true, 399, 300 ) && away.Gone( "a", 1, true, 400, 300 ),
			"a clerk away from the store for the whole limit leaves the shift" );
		check( !away.Gone( "a", 1, false, 401, 300 ) && !away.Gone( "a", 1, true, 402, 300 ) && !away.Gone( "a", 1, true, 701, 300 ),
			"coming back starts the count again" );
		check( !away.Gone( "a", 2, true, 0, 0 ) && !away.Gone( "a", 2, true, 1e9, 0 ), "0 turns the rule off" );
		away.Gone( "b", 1, true, 0, 300 );
		away.Forget( "b", 1 );
		check( !away.Gone( "b", 1, true, 1000, 300 ), "a new shift starts a new count" );

		var policy = BusinessPolicy.Parse( "{}" );
		var files = new Dictionary<string, byte[]>();
		var book = new BusinessBook( new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
			dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
			path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
			( path, bytes ) => files.Add( path, bytes ) ), () => 0d ) { GroupOf = id => policy.Type( id )?.Group };
		book.Load();
		var gunType = policy.Type( "store.gun" );
		book.Ensure( "site.a", "Shop A", gunType, "", policy, 1 );
		book.Ensure( "site.a", "Shop A", gunType, "downtown.trade_door086", policy, 2 );
		check( book.Get( "site.a" ).Premises == "downtown.trade_door086", "a stored business with no premises takes its site's building" );
		book.Ensure( "site.a", "Shop A", gunType, "downtown.other", policy, 3 );
		book.Ensure( "site.b", "Shop B", gunType, "", policy, 4 );
		book.Ensure( "site.b", "Shop B", gunType, "downtown.trade_door086", policy, 5 );
		check( book.Get( "site.a" ).Premises == "downtown.trade_door086" && book.Get( "site.b" ).Premises == "",
			"premises are never changed once set, or shared" );

		// Units that became one building: a built-in shop follows, a founded business keeps its owner and moves in.
		book.SetOwner( "site.a", 41, "Ada", policy, 6 );
		var found = book.Found( 42, "Bo", "Bo Guns", gunType, "downtown.trade_single150", policy, 7, out var own );
		var merged = new BusinessBook( new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
			dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
			path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
			( path, bytes ) => files.Add( path, bytes ) ), () => 0d )
			{ GroupOf = id => policy.Type( id )?.Group, Renamed = id => id.StartsWith( "downtown.trade_" ) ? "downtown.block_" + id[^3..] : id };
		merged.Load();
		check( merged.Get( "site.a" ) is { Owner: 41, Premises: "downtown.block_086" }, "an owned built-in shop goes to the building" );
		check( found == DrnBusinessRefusal.None && merged.Get( own ) is { Owner: 42, Founded: true, Premises: "" }, "a founded business keeps its owner" );
		check( !merged.MoveIn( own, 41, "downtown.block_150" ) && !merged.MoveIn( own, 42, "downtown.block_086" ), "only its owner, into a free building" );
		check( merged.MoveIn( own, 42, "downtown.block_150" ) && merged.Get( own ).Premises == "downtown.block_150", "and moves in" );

		var taxi = policy.Type( "service.taxi" );
		merged.Found( 43, "Cy", "Cy Cabs", taxi, "downtown.trade_single199", policy, 8, out var cabs );
		merged.SetOwner( cabs, 43, "Cy", policy, 9 );
		var reloaded = new BusinessBook( new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
			dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
			path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
			( path, bytes ) => files.Add( path, bytes ) ), () => 0d )
			{ GroupOf = id => policy.Type( id )?.Group, Renamed = id => id.StartsWith( "downtown.trade_" ) ? "downtown.block_" + id[^3..] : id };
		reloaded.Load();
		reloaded.MoveInWaiting( 43, "downtown.block_555" );
		check( reloaded.Get( cabs ) is { Owner: 43, Premises: "downtown.block_555" }, "a company with no counter moves in by itself" );

		var sale = BusinessPayouts.Sale( rec, BusinessEntryKind.Sale, 77, 10, 88, 100, 30, 5, Guid.NewGuid(), 1 );
		check( BusinessLogMerge.Confirmed( sale, rec.Account ) is { Kind: DrnBusinessLogKind.Sale, Amount: 100 },
			"a sale confirmed on retry is logged with what the buyer paid" );
		var stock = BusinessPayouts.Wholesale( rec, 77, 40, Guid.NewGuid(), 1 );
		check( BusinessLogMerge.Confirmed( stock, rec.Account ) is { Kind: DrnBusinessLogKind.Wholesale, Amount: -40 },
			"confirmed wholesale is logged as money out" );
		var wage = BusinessPayouts.Wage( rec, 77, 20, Guid.NewGuid(), 1 );
		check( BusinessLogMerge.Confirmed( wage, rec.Account ) is null, "wages log themselves" );

		// A founding fee retry after a restart must be the same entry, or the ledger refuses it and the fee is lost.
		var receipt = BusinessPayouts.Receipt( "register/5/bldg" );
		var first = BusinessPayouts.Registration( "", 5, 5000, receipt, 1 );
		var later = BusinessPayouts.Registration( "", 5, 5000, receipt, 999 );
		check( first?.Valid == true && first.Business == later.Business && first.Actor == later.Actor && first.Legs.SequenceEqual( later.Legs ),
			"the registration entry holds nothing that changes between retries but its time" );
		check( host.Contains( "BusinessPayouts.Registration( \"\", account," ), "founding posts the fee without a business id" );
		check( host.Contains( "if ( !business.Open ) { wageWarnings.Remove( business.Id ); continue; }" ), "a closed business pays no wages" );
		check( host.Contains( "else if ( LeftTheStore( businessBook.Get( id ), account, pawn, real ) )" ), "the duty sweep applies the absence rule" );
	}
}
