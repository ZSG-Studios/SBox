using System.Text.RegularExpressions;
using DarkRPNext.Client;
using static Sheets;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); checks++; }

	var code = AppContext.BaseDirectory;
	while ( !Directory.Exists( Path.Combine( code, "Code", "UI" ) ) ) code = Path.GetDirectoryName( code );
	code = Path.Combine( code, "Code" );
	var files = new[] { "UI", "Pips", "PhotoMode" }.SelectMany( f => Directory.GetFiles( Path.Combine( code, f ), "*.scss", SearchOption.AllDirectories ) )
		.Select( f => (Path.GetRelativePath( code, f ), File.ReadAllText( f )) ).ToList();
	var assets = Path.GetDirectoryName( code );
	while ( !Directory.Exists( Path.Combine( assets, "Assets", "circuit", "Client" ) ) ) assets = Path.GetDirectoryName( assets );
	assets = Path.Combine( assets, "Assets" );
	foreach ( var folder in DrnSandboxTheme.Folders.Where( f => Directory.Exists( Path.Combine( assets, f ) ) ) )
		files.AddRange( Directory.GetFiles( Path.Combine( assets, folder ), "*.scss", SearchOption.AllDirectories )
			.Select( f => (Path.GetRelativePath( assets, f ), File.ReadAllText( f )) ) );

	var palette = new DrnTheme.Palette( "#101418", "#182028", "#222C36", "#F0F4F8", "#FF8800", "#40C060", "#E0C040", "#E05050" );
	var css = DrnSandboxTheme.Css( palette, false, files );

	// Every Sandbox palette name gets our value, so a colour added upstream fails here.
	var darkNames = Regex.Matches( files.Single( f => f.Item1.Replace( '\\', '/' ).EndsWith( "Theme/Dark.scss" ) ).Item2, @"(?m)^\$([a-z0-9-]+)\s*:" )
		.Select( m => m.Groups[1].Value ).ToList();
	var ours = DrnSandboxTheme.Variables( palette, false );
	var missing = darkNames.Where( n => !ours.Contains( $"${n}:" ) ).ToList();
	Check( darkNames.Count >= 45 && missing.Count == 0, "palette names not covered: " + string.Join( ", ", missing ) );

	var mixins = files.Count( f => f.Item2.Contains( "@mixin component-theme" ) );
	Check( Regex.Matches( css, @"\.drn-sbx\.drn-sbx-theme \{ @include drn-theme-\d+; \}" ).Count == mixins, "every component theme is emitted once" );
	Check( !css.Contains( "@import" ) && !css.Contains( "@mixin component-theme" ), "no imports and no shared mixin name left" );

	NoUiHost.Install();
	var sheet = Sandbox.UI.StyleSheet.FromString( css, "drn-sandbox-test" );
	var selectors = sheet.Nodes.SelectMany( n => n.SelectorStrings ).ToList();
	Check( selectors.Count > 200, $"the engine parser read only {selectors.Count} selectors" );
	var loose = selectors.Where( s => !s.Contains( ".drn-sbx" ) ).Distinct().ToList();
	Check( loose.Count == 0, "rules outside our classes: " + string.Join( " | ", loose.Take( 8 ) ) );
	Check( selectors.Any( s => s.Contains( "spawnmenu", StringComparison.OrdinalIgnoreCase ) ), "the spawn menu is themed" );
	Check( DrnSandboxTheme.Css( palette, true, files ) != css, "high contrast changes the sheet" );

	// DrnSpawnHide removes these; the themed rules sit higher, so none of them may set display again.
	var unhide = sheet.Nodes.Where( n => n.Styles.Display is not null
		&& n.SelectorStrings.Any( s => Regex.IsMatch( s, @"\.(pip-overlay|tools-menu-slot|settings-bar|theme-toggle)$" ) ) )
		.SelectMany( n => n.SelectorStrings ).ToList();
	Check( unhide.Count == 0, "themed rules would show hidden parts: " + string.Join( " | ", unhide ) );

	// Colours written outside component-theme: nothing of Sandbox's own blue, white or grey is left in what we emit.
	var fixedColours = Regex.Matches( css, @"(?<![-\w$])(?:color|background-color|background|border[a-z-]*|scrollbar-color)\s*:[^;{}]*?(?<fixed>#137da3|#8fe5ff|(?<![\w$-])white(?![\w-])|rgb\(\s*221|rgba\(\s*46)", RegexOptions.IgnoreCase )
		.Where( m => !m.Value.Contains( "gradient" ) ).Select( m => m.Value ).Distinct().ToList();
	Check( fixedColours.Count == 0, "Sandbox colours left: " + string.Join( " | ", fixedColours.Take( 8 ) ) );
	Check( selectors.Any( s => s.Contains( "SaveMenu" ) ) && selectors.Any( s => s.Contains( "ResourceSelectPopup", StringComparison.OrdinalIgnoreCase ) ), "plain component rules are repeated" );
	Check( selectors.Any( s => s.Contains( "sg-page" ) && s.Contains( "sg-btn" ) ), "Safeguard's buttons are themed" );
	Check( selectors.Any( s => s.Contains( "track-active" ) ) && selectors.Any( s => s.Contains( "VectorControl" ) && s.Contains( "prefix-label" ) ), "engine sliders and axis chips are themed" );
	Check( selectors.Any( s => s.Contains( "circuit-tab" ) && s.Contains( "ct-section" ) ), "the Circuit tab's headings are themed" );
	var recoloured = DrnSandboxTheme.Recolour( "a { color: white; background-color: #000a; border: 1px solid #8fe5ff; }", palette );
	Check( recoloured == "a { color: #F0F4F8; background-color: #000a; border: 1px solid #FF8800; }", "literal colours map to roles: " + recoloured );

	// The player's menu choices: nothing at normal values; rules the engine accepts otherwise.
	var look = new DrnMenuLook( 75, "square" );
	var plates = look.SandboxRules( ".x", palette );
	Check( plates.Contains( "border-radius: 0px" ) && plates.Contains( "0.75)" ), "corners and opacity reach our prop list" );
	Check( plates.Contains( ".x DrnToolPanel, .x DrnUtilityPanel" ) && plates.Contains( "ToolsMenu > .tabbar" ), "and the tool half" );
	Check( DrnMenuLook.Normal.SandboxRules( ".x" ) == "" && DrnMenuLook.Normal.SandboxVariables( palette ) == "" && DrnMenuLook.Normal.Rules( palette ) == "", "normal menu choices add no rules" );
	var chosen = DrnSandboxTheme.Css( palette, false, files, look );
	Sandbox.UI.StyleSheet.FromString( chosen, "test-look.scss" );
	Sandbox.UI.StyleSheet.FromString( look.Rules( palette ), "test-look-menu.scss" );
	Check( chosen.Contains( "$ui-menu-radius: 0px" ), "the Q menu takes the corners" );
	// The Q menu is always the whole screen.
	Check( DrnSandboxTheme.Css( palette, false, files ).Contains( DrnMenuLook.FullScreenRules( ".drn-sbx.drn-sbx-theme" ) ), "the Q menu fills the screen" );

	// ---- every rule that would paint blue has one of ours over it ----
	// Read: the engine's own sheets (Sandbox.UI strings, core/styles/base), every Sandbox and add-on stylesheet, and
	// the style strings in add-on code. A new blue rule anywhere there fails here until it is covered.

	var root = Path.GetDirectoryName( code );
	var assetRoot = Path.Combine( root, "Assets" );
	var withSheets = Directory.GetDirectories( assetRoot ).Concat( Directory.GetDirectories( code ) )
		.Where( d => Path.GetFileName( d ) is not ("obj" or "bin" or "Roleplay" or "Properties") && Directory.GetFiles( d, "*.scss", SearchOption.AllDirectories ).Length > 0 )
		.Select( d => Path.GetFileName( d ) ).ToList();
	var unread = withSheets.Where( n => !DrnSandboxTheme.Folders.Contains( n, StringComparer.OrdinalIgnoreCase ) ).ToList();
	Check( unread.Count == 0, "folders with stylesheets the theme does not read: " + string.Join( ", ", unread ) );

	var sources = files.Where( f => !Regex.IsMatch( f.Item1.Replace( '\\', '/' ), @"Theme/(Light|Apply|Dark)\.scss$" ) )
		.Select( f => (Name: f.Item1, Text: f.Item2, Built: false) ).ToList();
	foreach ( var folder in Directory.GetDirectories( assetRoot ) )
		foreach ( var script in Directory.GetFiles( folder, "*.csx", SearchOption.AllDirectories ).Where( s => !s.Replace( '\\', '/' ).Contains( "/Server/" ) ) )
			foreach ( Match m in Regex.Matches( File.ReadAllText( script ), "StyleSheet\\.(?:Parse|FromString)\\(\\s*\\$?@\"(?<css>(?:[^\"]|\"\")*)\"" ) )
				sources.Add( (Path.GetRelativePath( assetRoot, script ), m.Groups["css"].Value.Replace( "\"\"", "\"" ), true) );

	var bin = System.Reflection.CustomAttributeExtensions.GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>( typeof( NoUiHost ).Assembly )
		.Single( a => a.Key == "SboxBin" ).Value;
	var engine = 0;
	using ( var pe = new System.Reflection.PortableExecutable.PEReader( File.OpenRead( Path.Combine( bin, "Sandbox.UI.dll" ) ) ) )
	{
		var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader( pe );
		for ( var h = System.Reflection.Metadata.Ecma335.MetadataTokens.UserStringHandle( 1 ); !h.IsNil;
			h = System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetNextHandle( metadata, h ) )
		{
			var text = metadata.GetUserString( h );
			if ( !text.Contains( '{' ) || !text.Contains( ':' ) || text.Contains( "</" ) ) continue;
			sources.Add( ("Sandbox.UI #" + engine++, text, true) );
		}
	}
	foreach ( var sheetFile in Directory.GetFiles( Path.GetFullPath( Path.Combine( bin, "..", "..", "core", "styles" ) ), "*.scss", SearchOption.AllDirectories ) )
		sources.Add( (Path.GetFileName( sheetFile ), File.ReadAllText( sheetFile ), true) );

	var full = DrnSandboxTheme.Css( palette, false, files );
	var emitted = Rules( full );
	var left = emitted.Where( r => !r.Statement.StartsWith( '$' ) && Blue( r.Statement ) ).Select( r => r.Selector + " { " + r.Statement + " }" ).Distinct().ToList();
	Check( left.Count == 0, "blue left in what we emit: " + string.Join( " | ", left.Take( 8 ) ) );

	// A variable declared inside a rule block is read back as a malformed rule by the engine's parser.
	var redeclared = emitted.Where( r => r.Statement.StartsWith( '$' ) && r.Selector.Length > 0 ).Select( r => r.Selector + " { " + r.Statement + " }" ).Distinct().ToList();
	Check( redeclared.Count == 0, "variables inside rule blocks: " + string.Join( " | ", redeclared.Take( 8 ) ) );

	var overrides = emitted.Where( r => !r.InMixin ).Select( r => (Key: Key( r.Statement ), r.Selector) ).Where( r => r.Key is not null )
		.GroupBy( r => r.Key ).ToDictionary( g => g.Key, g => g.Select( r => r.Selector ).Distinct().ToList() );
	var painted = overrides.Where( g => !g.Key.StartsWith( '@' ) ).SelectMany( g => g.Value ).ToHashSet();
	var bare = new List<string>();
	var covered = 0;
	foreach ( var source in sources )
	{
		// A sheet on disk gets our variables when it is mirrored. A string in code, the engine's sheets and a
		// gradient outside component-theme are built with Sandbox's own, which are blue.
		var themed = source.Text.Contains( "@mixin component-theme" );
		foreach ( var rule in Rules( source.Text ) )
		{
			if ( rule.InMixin || rule.Statement.StartsWith( '$' ) || Key( rule.Statement ) is not { } key ) continue;
			var stock = source.Built || !themed && rule.Statement.Contains( "gradient(" );
			if ( !Blue( rule.Statement ) && !(stock && Stock( rule.Statement )) ) continue;
			var found = overrides.TryGetValue( key, out var same ) && same.Any( s => Covers( s, rule.Selector ) )
				|| key.StartsWith( '@' ) && painted.Any( s => Covers( s, rule.Selector ) );
			if ( found ) covered++;
			else bare.Add( $"{source.Name}: {rule.Selector} {{ {rule.Statement} }}" );
		}
	}
	Check( engine > 20 && covered > 60, $"the coverage check read too little: {engine} engine sheets, {covered} blue rules" );
	Check( bare.Count == 0, $"{bare.Count} blue rules with nothing over them (add these classes to AddonColours in DrnSandboxTheme.cs):\n" + string.Join( "\n", bare.Distinct() ) );

	var lost = sources.SelectMany( s => Regex.Matches( s.Text, @"(?m)^\s*\$([\w-]+)\s*:\s*([^;]+);" ) )
		.Where( m => Blue( "color: " + m.Groups[2].Value ) && !ours.Contains( $"${m.Groups[1].Value}:" ) ).Select( m => m.Groups[1].Value ).Distinct().ToList();
	Check( lost.Count == 0, "blue variables we do not set: " + string.Join( ", ", lost ) );

	Console.WriteLine( $"SandboxTheme passed {checks} checks: {mixins} component themes, {selectors.Count} selectors." );
} );

// Flat view of a stylesheet: each statement with its whole selector. component-theme mixins (ours: drn-theme-N)
// count as ordinary rules; other mixins are marked, keyframes are left out.
public static class Sheets
{
	public static List<(string Selector, string Statement, bool InMixin)> Rules( string css )
	{
		var rules = new List<(string, string, bool)>();
		Walk( Regex.Replace( css, @"/\*.*?\*/|(?<![:\w])//[^\n]*", "", RegexOptions.Singleline ), new[] { "" }, false, rules );
		return rules;
	}

	private static void Walk( string text, string[] parents, bool mixin, List<(string, string, bool)> rules )
	{
		int start = 0, depth = 0, open = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			var c = text[i];
			if ( c is '"' or '\'' )
			{
				var close = text.IndexOf( c, i + 1 );
				if ( close > 0 ) i = close;
				continue;
			}
			if ( c == '{' && depth++ == 0 ) open = i;
			else if ( c == '}' && --depth == 0 )
			{
				var head = text[start..open].Trim();
				var body = text[(open + 1)..i];
				start = i + 1;
				if ( Regex.IsMatch( head, @"^@mixin (component-theme|drn-theme-\d+)" ) ) Walk( body, parents, mixin, rules );
				else if ( head.StartsWith( "@mixin " ) ) Walk( body, parents, true, rules );
				else if ( head.StartsWith( '@' ) ) continue;
				else Walk( body, parents.SelectMany( p => head.Split( ',' ).Select( s => Join( p, s.Trim() ) ) ).ToArray(), mixin, rules );
			}
			else if ( c == ';' && depth == 0 )
			{
				Add( text[start..i], parents, mixin, rules );
				start = i + 1;
			}
		}
		if ( depth == 0 ) Add( text[start..], parents, mixin, rules );
	}

	private static void Add( string statement, string[] parents, bool mixin, List<(string, string, bool)> rules )
	{
		statement = statement.Trim();
		if ( statement.Length == 0 ) return;
		foreach ( var p in parents ) rules.Add( (p, statement, mixin) );
	}

	private static string Join( string parent, string part ) =>
		Regex.Replace( (part.StartsWith( '&' ) ? parent + part[1..] : parent + " " + part).Replace( '>', ' ' ), @"\s+", " " ).Trim().ToLowerInvariant();

	// What a statement paints: a colour property, or an include of one of Sandbox's mixins that use its blue.
	public static string Key( string statement )
	{
		var include = Regex.Match( statement, @"^@include (?:drn-c-)?(ui-selected|ui-selectable|ui-focus-ring|ui-sidebar-row|ui-sidebar-heading|ui-text-entry)(?![\w-])" );
		if ( include.Success ) return "@" + include.Groups[1].Value;
		var property = Regex.Match( statement, @"^(color|background(?:-color|-image|-tint)?|border(?:-(?:left|right|top|bottom))?(?:-color)?|scrollbar-color|box-shadow|outline(?:-color)?|caret-color)\s*:" );
		if ( !property.Success ) return null;
		var name = property.Groups[1].Value;
		return name.StartsWith( "border" ) ? "border" : name.StartsWith( "background" ) ? "background" : name.StartsWith( "outline" ) ? "outline" : name;
	}

	public static bool Stock( string statement ) => Regex.IsMatch( statement,
		@"\$(ui-blue|ui-blue-soft|color-accent|hud-accent|ui-selected-bg|ui-selected-text|ui-hover-border|ui-hover-fill|ui-catalog-selected-bg|ui-sidebar-heading-text|ui-tile-outline|ui-button-bg|ui-row-hover-outline)(?![\w-])|^@include (ui-selected|ui-selectable|ui-focus-ring|ui-sidebar-row|ui-sidebar-heading|ui-text-entry)(?![\w-])" );

	// A saturated colour between teal and violet, written out or by name. The hue strip's own rainbow is not one.
	public static bool Blue( string statement )
	{
		var colon = statement.IndexOf( ':' );
		if ( colon < 0 || statement.Contains( "red, yellow" ) ) return false;
		foreach ( Match m in Regex.Matches( statement[(colon + 1)..], @"#([0-9a-fA-F]{3,8})\b|rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)|(?<![\w$.-])(blue|cyan|aqua|dodgerblue|cornflowerblue|royalblue|skyblue|deepskyblue|steelblue)(?![\w-])" ) )
		{
			if ( m.Groups[5].Success ) return true;
			int r, g, b;
			if ( m.Groups[1].Success )
			{
				var hex = m.Groups[1].Value;
				if ( hex.Length is 3 or 4 ) hex = string.Concat( hex.Select( c => $"{c}{c}" ) );
				if ( hex.Length is not (6 or 8) ) continue;
				(r, g, b) = (Convert.ToInt32( hex[..2], 16 ), Convert.ToInt32( hex[2..4], 16 ), Convert.ToInt32( hex[4..6], 16 ));
			}
			else (r, g, b) = (int.Parse( m.Groups[2].Value ), int.Parse( m.Groups[3].Value ), int.Parse( m.Groups[4].Value ));
			int max = Math.Max( r, Math.Max( g, b ) ), min = Math.Min( r, Math.Min( g, b ) );
			if ( max - min < 40 ) continue;
			var hue = max == r ? 60f * (g - b) / (max - min) : max == g ? 120f + 60f * (b - r) / (max - min) : 240f + 60f * (r - g) / (max - min);
			if ( hue < 0 ) hue += 360;
			if ( hue is >= 165 and < 280 ) return true;
		}
		return false;
	}

	// Ours reaches theirs: the same classes and states on the element itself, under their outermost selector.
	public static bool Covers( string ours, string theirs )
	{
		var a = ours.Split( ' ' ).Select( Parts ).ToList();
		var b = theirs.Split( ' ' ).Select( Parts ).ToList();
		return a[^1].SetEquals( b[^1] ) && (b.Count == 1 || a.Take( a.Count - 1 ).Any( p => b[0].IsSubsetOf( p ) ));
	}

	private static HashSet<string> Parts( string compound ) =>
		Regex.Matches( compound, @"::?[\w-]+(?:\([^)]*\))?|[.#]?[\w-]+" ).Select( m => m.Value ).ToHashSet();
}

// The parser asks the running UI for a file mount; a bare one with none is enough here.
public class NoUiHost : System.Reflection.DispatchProxy
{
	protected override object Invoke( System.Reflection.MethodInfo method, object[] args ) => null;

	public static void Install()
	{
		var assembly = typeof( Sandbox.UI.StyleSheet ).Assembly;
		var contract = assembly.GetType( "Sandbox.UI.IUIContext", true );
		var host = typeof( System.Reflection.DispatchProxy ).GetMethods().Single( m => m.Name == "Create" && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 2 )
			.MakeGenericMethod( contract, typeof( NoUiHost ) ).Invoke( null, null );
		var field = assembly.GetType( "Sandbox.UI.UIContext", true ).GetField( "GetCurrent", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic );
		field.SetValue( null, System.Linq.Expressions.Expression.Lambda( field.FieldType, System.Linq.Expressions.Expression.Constant( host, contract ) ).Compile() );
	}
}
