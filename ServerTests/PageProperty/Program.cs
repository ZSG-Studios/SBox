var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	DrnPropertyPage.CheckProperty( Check );
	Console.WriteLine( $"Property page behaviour passed: {checks} checks." );
} );
