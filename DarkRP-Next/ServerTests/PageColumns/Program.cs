// The M menu is full screen: neighbouring cards share a row, nothing leaves a hole, inputs do not stretch.
return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	string Ui( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "ui", name ) );
	string Halves( string cards ) => string.Concat( Grid.Halves( cards.Select( c => c == 'c' ).ToArray() ).Select( h => h ? 'h' : '-' ) );

	Check( Halves( "" ) == "" && Halves( "c" ) == "-", "a lone card keeps the full width" );
	Check( Halves( "cc" ) == "hh" && Halves( "cccc" ) == "hhhh", "cards pair up" );
	Check( Halves( "ccc" ) == "hh-", "the odd card spans the row instead of leaving a hole" );
	Check( Halves( "xccx" ) == "-hh-" && Halves( "cxc" ) == "---", "headings and notes span the row and break a pair" );

	foreach ( var page in new[] { "Messages", "Property", "Payments", "Home", "Reports" } )
		Check( Ui( $"Drn{page}Page.razor" ).Contains( "<DrnPage Columns=@true" ), page + " uses the width" );
	Check( Ui( "DrnComponents.scss" ).Contains( ".drn-page .drn-field, .drn-page .drn-search { max-width: $drn-sheet-width; }" ), "no stretched input" );
	// 4:3 to 32:9: no band beside the pages, no strip after the last hotbar slot, and long lists use the width.
	Check( Ui( "DrnTokens.scss" ).Contains( "$drn-page-max: 100%;" ), "pages have no largest width" );
	var cells = Ui( "DrnInventoryPage.razor.scss" ).Split( '\n' ).Single( line => line.StartsWith( ".inv-bar-cells > .inv-cell {" ) );
	Check( cells.Contains( "flex-grow: 1" ) && !cells.Contains( "max-width" ), "hotbar cells fill their row" );
	Check( Ui( "DrnPropertyPage.razor" ).Contains( "drn-grid cols-4 fit drn-property-rows" ), "properties are listed in columns" );

	Console.WriteLine( $"PageColumns passed {checks} checks." );
} );
