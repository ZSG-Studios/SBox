var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	DrnHomePage.CheckHome( Check );
	DrnHelpPage.CheckHelp( Check );
	DrnPlayerHud.CheckPortrait( Check );
	DrnMenuKeys.CheckMessagesKey( Check );
	TextChecks.Run( Check );
	Console.WriteLine( $"Home, Help and Messages key behaviour passed: {checks} checks." );
} );
