using System.Reflection;
using System.Text.RegularExpressions;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	var root = typeof( Contract ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First( x => x.Key == "Roleplay" ).Value;
	var checks = 0;
	var failed = new List<string>();
	void Check( bool pass, string label ) { if ( pass ) checks++; else failed.Add( label ); }

	// Each rule first refuses a bad sample, so a broken pattern cannot pass silently.
	Check( Contract.PageFaults( "<root>\n\t<DrnPage Title=\"A\">\n\t</DrnPage>\n</root>" ).Count == 0, "control: one page is accepted" );
	foreach ( var bad in new[] {
		"<root>\n\t<div>\n\t</div>\n</root>",
		"<root>\n\t<DrnPage Title=\"A\">\n\t</DrnPage>\n\t<div class=\"old\">\n\t</div>\n</root>",
		"<root>\n\t<DrnPage Title=\"A\">\n\t</DrnPage>\n\t<DrnPage Title=\"B\">\n\t</DrnPage>\n</root>",
		"<root>\n\t@if ( x )\n\t{\n\t\t<div></div>\n\t}\n\t<DrnPage Title=\"A\">\n\t</DrnPage>\n</root>",
		"<root>\n\t@foreach ( var x in y )\n\t{\n\t}\n\t<DrnPage Title=\"A\">\n\t</DrnPage>\n</root>" } )
		Check( Contract.PageFaults( bad ).Count > 0, "control: refused " + bad.Replace( "\n", " " ) );
	Check( Contract.Fonts( ".a { font-family: Arial; }" ).Any() && !Contract.Fonts( ".a { font-family: $drn-font; }" ).Any(), "control: font rule" );

	// The rail's own list, so a new destination is covered without editing this file. Home is not in it.
	var shell = File.ReadAllText( Path.Combine( root, "Client", "DrnMenuShell.Shell.cs" ) );
	var list = Regex.Match( shell, @"\[""inventory""[^\]]*\]" ).Value;
	var ids = Regex.Matches( list, "\"([a-z]+)\"" ).Select( m => m.Groups[1].Value ).Prepend( "home" ).ToList();
	Check( ids.Count >= 16, $"the rail ids were read ({ids.Count})" );

	var razor = Directory.GetFiles( root, "*.razor", SearchOption.AllDirectories ).ToLookup( Path.GetFileName, StringComparer.OrdinalIgnoreCase );
	// DrnMenuPageHost finds Drn<Id>Page by name; Settings is the shell's own component.
	var names = new Queue<(string Id, string File)>( ids.Select( id => (id, id == "settings" ? "DrnSettings.razor" : $"Drn{id}Page.razor") ) );
	var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
	while ( names.TryDequeue( out var next ) )
	{
		var (id, name) = next;
		if ( !seen.Add( name ) ) continue;
		var files = razor[name].ToArray();
		Check( files.Length == 1, $"{id}: one {name} ({files.Length})" );
		if ( files.Length != 1 ) continue;
		var delegated = new List<string>();
		var faults = Contract.PageFaults( File.ReadAllText( files[0] ), delegated );
		foreach ( var sub in delegated ) names.Enqueue( ($"{id} > {sub}", sub + ".razor") );
		Check( faults.Count == 0, $"{id}: {string.Join( "; ", faults )}" );
	}

	// One font: the theme's token, or an icon font.
	var tokens = File.ReadAllText( Path.Combine( root, "Client", "Interface", "Theme", "DrnTokens.scss" ) );
	Check( Regex.IsMatch( tokens, @"(?m)^\$drn-font:\s*""Inter"";" ) && Regex.IsMatch( tokens, @"(?m)^\$drn-ui-font:\s*\$drn-font;" ), "the font tokens name Inter" );
	var styled = Directory.GetFiles( root, "*.*", SearchOption.AllDirectories ).Where( f => f.EndsWith( ".scss" ) || f.EndsWith( ".razor" ) ).ToList();
	Check( styled.Count > 100, $"the sheets and components were found ({styled.Count})" );
	foreach ( var file in styled )
	{
		var other = Contract.Fonts( File.ReadAllText( file ) ).ToList();
		Check( other.Count == 0, $"{Path.GetRelativePath( root, file )}: other font {string.Join( ", ", other )}" );
	}

	if ( failed.Count > 0 ) throw new Exception( $"{failed.Count} page contract check(s) failed ({checks} passed):\n" + string.Join( "\n", failed ) );
	Console.WriteLine( $"PageContract passed {checks} checks ({ids.Count} rail pages)" );
}

static class Contract
{
	/// <summary>Why a component's markup is not exactly one DrnPage, reading the lines one indent level inside the root. A page may
	/// instead switch between sub-pages in an @if chain; those are returned in <paramref name="delegated"/> to be checked too.</summary>
	public static List<string> PageFaults( string text, List<string> delegated = null )
	{
		var faults = new List<string>();
		text = Regex.Replace( text.Replace( "\r", "" ), @"@\*.*?\*@", "", RegexOptions.Singleline );
		var inner = Regex.Match( text, @"(?ms)^<root\b.*?>[ \t]*\n(.*?)^</root>" );
		if ( !inner.Success ) { faults.Add( "no <root> block" ); return faults; }
		var pages = 0;
		var branch = false;
		var ghost = false;
		var inPage = false;
		var branches = new List<string>();
		foreach ( var raw in inner.Groups[1].Value.Split( '\n' ) )
		{
			var depth = Regex.Match( raw, @"^(\t| {4})*" ).Groups[1].Captures.Count;
			var line = raw.Trim();
			// A page's own content is its business, whatever its indentation.
			if ( inPage ) { inPage = !(depth <= 2 && line == "</DrnPage>"); continue; }
			if ( Regex.IsMatch( line, @"^(@if\b|else\b)" ) && depth == 1 ) { branch = true; continue; }
			if ( branch && depth == 2 && line.StartsWith( '<' ) )
			{
				var sub = Regex.Match( line, @"^<(Drn\w+Page)\b.*/>$" );
				if ( sub.Success ) branches.Add( sub.Groups[1].Value );
				else faults.Add( "beside the page: " + line );
				continue;
			}
			if ( depth != 1 || !(line.StartsWith( '<' ) || line.StartsWith( '@' ) || line == "}") ) continue;
			if ( line == "}" ) { branch = false; continue; }
			if ( Regex.IsMatch( line, @"^<DrnPage\b" ) ) { pages++; inPage = !line.EndsWith( "/>" ); continue; }
			// Code blocks draw nothing; the inventory's drag ghost floats over the page and takes no layout space.
			if ( line.StartsWith( "@{" ) ) continue;
			if ( line.StartsWith( "<div class=\"inv-ghost-layer\"" ) ) { ghost = true; continue; }
			if ( line == "</div>" && ghost ) { ghost = false; continue; }
			faults.Add( "beside the page: " + line );
		}
		if ( pages != 1 ) faults.Add( $"{pages} DrnPage elements" );
		delegated?.AddRange( branches );
		return faults;
	}

	public static IEnumerable<string> Fonts( string text ) => Regex.Matches( text, @"font-family\s*:\s*([^;}\n]+)" )
		.Select( m => m.Groups[1].Value.Trim() )
		.Where( v => v is not ("$drn-font" or "$drn-ui-font" or "\"Material Icons\"" or "\"Material Symbols Outlined\"") );
}
