var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	DrnCityPage.CheckOverview( Check );
	DrnCityPage.CheckNotices( Check );
	DrnCityPage.CheckEventPicker( Check );
	DrnCityPage.CheckGovernment( Check );
	Console.WriteLine( $"City page behaviour passed: {checks} checks." );
} );
