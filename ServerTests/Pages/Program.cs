var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	DrnPaymentsPage.CheckReceipts( Check );
	DrnCityPage.CheckPlaces( Check );
	DrnCityPage.CheckMap( Check );
	DrnAppearanceCard.CheckCard( Check );
	DrnPropertyPage.CheckAccess( Check );
	DrnJobsPage.CheckOpenings( Check );
	Console.WriteLine( $"Page behaviour passed: {checks} checks." );
} );
