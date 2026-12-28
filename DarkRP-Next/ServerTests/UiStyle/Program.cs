using System.Text.RegularExpressions;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var root = Path.Combine( AppContext.BaseDirectory, "rp" );
	var screens = new[] { "Spawn", "Loadouts", "Theme", "Build", "Settings", "Staff" };
	var sheets = screens.SelectMany( s => Directory.GetFiles( Path.Combine( root, "Client", "Interface", s ), "*.scss" ) ).ToList();
	Check( sheets.Count >= 15, "the stylesheets of the six screen folders were copied" );

	// Each rule first rejects a bad sample, so a broken pattern cannot pass silently.
	Check( Style.RawValues( ".a { width: 12px; }" ).Any() && Style.RawValues( ".a { color: #ff0000; }" ).Any()
		&& !Style.RawValues( "$drn-x: 12px; // 4px\n.a { width: $drn-x; }" ).Any(), "raw value rule" );
	Check( Style.Fonts( ".a { font-family: Arial; }" ).Any() && !Style.Fonts( ".a { font-family: $drn-font; }" ).Any(), "font rule" );
	Check( Style.Resizes( ".row { &.selected { padding: 4px; } }" ).Any() && Style.Resizes( ".row.active .x { width: 1px; }" ).Any()
		&& !Style.Resizes( ".chosen-text { gap: 0; }" ).Any() && !Style.Resizes( ".row { width: 4px; &.selected { border-color: red; } .y { height: 1px; } }" ).Any(), "selection rule" );

	foreach ( var path in sheets )
	{
		var name = Path.GetFileName( path );
		var text = File.ReadAllText( path );
		var raw = Style.RawValues( text ).ToList();
		Check( raw.Count == 0, $"{name} uses Theme tokens, not raw px or colours: {string.Join( " | ", raw )}" );
		var fonts = Style.Fonts( text ).ToList();
		Check( fonts.Count == 0, $"{name} uses the one UI font: {string.Join( " | ", fonts )}" );
		var resized = Style.Resizes( text ).ToList();
		Check( resized.Count == 0, $"{name} never resizes a selected element: {string.Join( " | ", resized )}" );
		Check( !text.Contains( "drop-shadow" ) && !text.Contains( "text-stroke" ), $"{name} puts no outline or halo on art" );
	}

	// D-32 and D-08 hold for every stylesheet, not only UI Detail's folders.
	foreach ( var path in Directory.GetFiles( root, "*.scss", SearchOption.AllDirectories ).Except( sheets ) )
	{
		var name = Path.GetRelativePath( root, path );
		var text = File.ReadAllText( path );
		var resized = Style.Resizes( text ).ToList();
		Check( resized.Count == 0, $"{name} never resizes a selected element: {string.Join( " | ", resized )}" );
		Check( !text.Contains( "drop-shadow" ) && !text.Contains( "text-stroke" ), $"{name} puts no outline or halo on art" );
	}

	// U1-26 for the menu shell sheet: its values are named at the top, where the Client suite reads them.
	var shellSheet = File.ReadAllText( Path.Combine( root, "Client", "DrnMenuShell.razor.scss" ) );
	var shellRaw = Style.RawValues( shellSheet ).ToList();
	Check( shellRaw.Count == 0, $"the menu shell sheet uses tokens, not raw px or colours: {string.Join( " | ", shellRaw )}" );

	// The engine scores a selector list by its first match: the active rail entry must lead with :focus to keep its fill.
	var shell = File.ReadAllText( Path.Combine( root, "Client", "DrnMenuShell.Theme.cs" ) );
	Check( Regex.IsMatch( shell, @"home-nav > button\.primary\.drn-btn:focus,\s+DrnMenuShell[^\r\n]*button\.primary\.drn-btn:hover,\s+DrnMenuShell[^\r\n]*button\.primary\.drn-btn \{" ),
		"the active rail entry's fill rule lists its state selectors first" );

	// Every hotkey is an action or a DrnControls chord. Only menu navigation and modifier keys are read by name.
	var fixedKeys = new HashSet<string> { "UPARROW", "DOWNARROW", "LEFTARROW", "RIGHTARROW", "ENTER", "TAB", "ESCAPE",
		"PGUP", "PGDN", "PAGEUP", "PAGEDOWN", "HOME", "END", "ALT", "RALT", "CTRL", "RCTRL", "SHIFT", "RSHIFT" };
	// The engine's calc() throws parentheses away: (a + b) * c is worked out as a + b * c (Sandbox.System/UI/Calc).
	var grouped = new Regex( @"calc\([^;{}]*?(?<![A-Za-z-])\(" );
	Check( grouped.IsMatch( "width: calc( ( $a + $b ) * -0.5 );" ) && !grouped.IsMatch( "width: calc( $a * 2 + $b );" ), "calc parentheses rule" );
	var nested = Directory.GetFiles( root, "*.scss", SearchOption.AllDirectories ).Where( p => grouped.IsMatch( File.ReadAllText( p ) ) ).Select( Path.GetFileName ).ToList();
	Check( nested.Count == 0, "no calc() relies on parentheses: " + string.Join( " | ", nested ) );

	Check( Style.Keys( "Input.Keyboard.Pressed( \"F6\" )" ).Single() == "F6", "hotkey rule" );
	var code = Directory.GetFiles( root, "*.cs", SearchOption.AllDirectories )
		.Concat( Directory.GetFiles( root, "*.razor", SearchOption.AllDirectories ) )
		.Where( f => !f.EndsWith( ".Dev.cs" ) ).ToList();
	Check( code.Count > 300, "the roleplay sources were copied" );
	var bound = code.SelectMany( f => Style.Keys( File.ReadAllText( f ) ).Where( k => !fixedKeys.Contains( k ) )
		.Select( k => $"{Path.GetFileName( f )}: {k}" ) ).ToList();
	Check( bound.Count == 0, "no hotkey is hard-coded: " + string.Join( " | ", bound ) );

	Console.WriteLine( $"UiStyle passed {checks} checks" );
}

static class Style
{
	private static string Strip( string scss ) =>
		Regex.Replace( Regex.Replace( scss, @"/\*.*?\*/", "", RegexOptions.Singleline ), @"(?<!:)//[^\n]*", "" );

	// Token definitions ($name: value;) are the one place a raw value belongs.
	internal static IEnumerable<string> RawValues( string scss ) => Strip( scss ).Split( '\n' )
		.Where( l => !l.TrimStart().StartsWith( '$' ) )
		.Where( l => Regex.IsMatch( l, @"(?<![\w$-])\d*\.?\d+px\b|#[0-9a-fA-F]{6}\b|rgba?\(\s*\d" ) )
		.Select( l => l.Trim() );

	internal static IEnumerable<string> Fonts( string scss ) => Regex.Matches( Strip( scss ), @"font-family\s*:\s*([^;}]+)" )
		.Select( m => m.Groups[1].Value.Trim() )
		.Where( v => v is not ("$drn-font" or "$drn-ui-font" or "\"Material Icons\"" or "\"Material Symbols Outlined\"") );

	/// <summary>Box-size declarations inside a rule whose selector (or an ancestor's) names a selected state.</summary>
	internal static IEnumerable<string> Resizes( string scss )
	{
		var text = Regex.Replace( Strip( scss ), @"#\{[^}]*\}", "x" );
		var selectors = new Stack<string>();
		var start = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] is not ('{' or '}' or ';') ) continue;
			var part = text[start..i].Trim();
			start = i + 1;
			if ( text[i] == '{' ) { selectors.Push( part ); continue; }
			if ( selectors.Any( s => Regex.IsMatch( s, @"\.(selected|active|chosen|checked)(?![\w-])|:checked\b" ) )
				&& Regex.IsMatch( part, @"^(min-|max-)?(width|height)\s*:|^(padding|margin)(-\w+)?\s*:|^(border(-\w+)?-width|border|font-size|flex-basis|flex-grow|gap)\s*:" ) )
				yield return $"{selectors.Peek()} {{ {part} }}";
			if ( text[i] == '}' && selectors.Count > 0 ) selectors.Pop();
		}
	}

	internal static IEnumerable<string> Keys( string code ) =>
		Regex.Matches( code, @"Keyboard\.(?:Pressed|Down|Released)\(\s*""([^""]+)""" ).Select( m => m.Groups[1].Value );
}
