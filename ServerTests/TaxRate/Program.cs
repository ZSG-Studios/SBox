using DarkRPNext;
using Sandbox;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		Console.WriteLine( "ok   " + label );
		checks++;
	}

	var game = new GameManager { CityHead = 7 };
	game.cityBudgetConfig.Current = CityBudgetPolicy.Parse( "{\"SalesTaxPercent\":5,\"TaxMin\":0,\"TaxMax\":20}" );
	Businesses.Host = game;
	var shop = new BusinessRecord( BusinessRecord.CurrentVersion, "site.gun1", "Gun store", "store.gun", 900, 42, "Owner", "", false, 0, true, [], [], 1 );
	int Treasury( BusinessEntry sale ) => (int)BusinessPayouts.DeltaFor( sale, BusinessAccounts.Treasury );
	BusinessEntry Sell() => BusinessPayouts.Sale( shop, BusinessEntryKind.Sale, 0, 0, 55, 200, 0, Businesses.SalesTaxPercent, Guid.NewGuid(), 1 );

	Check( Treasury( Sell() ) == 10, "P-09 with no budget set, a $200 sale pays the configured 5% to the treasury" );
	Check( game.Set( 7, 15 ) == DrnBusinessRefusal.None && Treasury( Sell() ) == 30, "P-09 the Mayor sets 15% and the very next sale pays it" );
	Check( game.Set( 8, 1 ) == DrnBusinessRefusal.NotMayor && game.Set( 7, 21 ) == DrnBusinessRefusal.OutOfBounds && Treasury( Sell() ) == 30,
		"P-09 someone else, or a rate above the maximum, changes nothing" );
	FileSystem.Data.Fail = true;
	Check( game.Set( 7, 0 ) == DrnBusinessRefusal.Unavailable && Treasury( Sell() ) == 30, "P-09 a budget that could not be saved does not apply" );
	FileSystem.Data.Fail = false;
	Check( game.Set( 7, 0 ) == DrnBusinessRefusal.None && Treasury( Sell() ) == 0, "P-09 0% takes nothing" );
	game.Set( 7, 15 );
	game.CityHead = 0;
	Check( Treasury( Sell() ) == 10, "P-09 with the Mayor gone, sales go back to the configured rate" );

	Console.WriteLine( $"TaxRate passed {checks} checks" );
} );
