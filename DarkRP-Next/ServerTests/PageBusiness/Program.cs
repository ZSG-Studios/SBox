var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	DrnBusinessPage.CheckPage( Check );
	DrnCityPage.CheckBudget( Check );
	DrnStoreScreen.CheckOffer( Check );
	Console.WriteLine( $"Business page, budget and store offer behaviour passed: {checks} checks." );
} );
