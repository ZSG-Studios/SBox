var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	DrnWorkspaceNav.CheckDrawer( Check );
	DrnCharacterPage.CheckRename( Check );
	PrivateReplies.CheckKeys( Check );
	DrnShopPage.CheckIcons( Check );
	RetryChecks.Check( Check );
	Console.WriteLine( $"Shell and character behaviour passed: {checks} checks." );
} );
