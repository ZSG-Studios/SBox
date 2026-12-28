var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	DrnJobsPage.CheckListing( Check );
	DrnJobsPage.CheckDetail( Check );
	DrnJobsPage.CheckApplications( Check );
	DrnJobsPage.CheckAlerts( Check );
	Console.WriteLine( $"Jobs page behaviour passed: {checks} checks." );
} );
