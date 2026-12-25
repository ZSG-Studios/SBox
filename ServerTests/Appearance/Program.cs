using System.Reflection;
using System.Text.RegularExpressions;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

var passed = 0;
var failed = new List<string>();
void Check( bool ok, string what ) { if ( ok ) passed++; else failed.Add( what ); Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); }

var root = typeof( Program ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
var rp = Environment.GetEnvironmentVariable( "DRN_CODE" ) ?? Path.Combine( root, "Code", "Roleplay" );
string Source( string path ) => File.ReadAllText( Path.Combine( rp, path ) );

return GuardedRunner.Run( () =>
{
	const long me = 76561198000000001;
	void Join( long id ) => Connection.Local = id == 0 ? null : new Connection { SteamId = new SteamIdValue { Value = id } };
	Join( me );

	// Presets and colours.
	var presets = new[] { DrnTheme.Default, DrnTheme.Gray, DrnTheme.Dawn };
	Check( presets.All( p => p.Readable ) && presets.Distinct().Count() == 3, "three presets, each readable (4.5:1 text, 3:1 indicators)" );
	foreach ( var (name, preset) in new[] { "default", "gray", "dawn" }.Zip( presets ) )
	{
		var applied = DrnTheme.TryApply( preset );
		DrnTheme.EndPreview(); // forgets the colours in memory, so they are read again from the saved record
		var css = DrnThemeSheet.Current.Css;
		Check( applied && DrnTheme.Current == preset && preset.Values.All( css.Contains ), $"the {name} preset is saved, read back and styles with all eight colours" );
	}
	var names = new[] { "background", "panel", "raised", "text", "accent", "success", "warning", "danger" };
	for ( var i = 0; i < 8; i++ )
	{
		var values = DrnTheme.Default.Values.ToArray();
		values[i] = i < 3 ? "#101010" : i == 3 ? "#FFFFFF" : "#55CCFF";
		var custom = DrnTheme.Parse( values );
		var applied = DrnTheme.TryApply( custom );
		DrnTheme.EndPreview();
		Check( applied && DrnTheme.Current == custom && DrnThemeSheet.Current.Css.Contains( values[i] ), $"a custom {names[i]} colour is saved and used" );
	}
	var kept = DrnTheme.Current;
	Check( !DrnTheme.TryApply( DrnTheme.Default with { Text = DrnTheme.Default.Background } ) && !DrnTheme.TryApply( DrnTheme.Default with { Accent = "red" } )
		&& DrnTheme.Current == kept, "unreadable or malformed colours are refused and the old ones stay" );
	Game.Cookies.Store["drn.ui.v1"] = "nonsense"; DrnTheme.EndPreview();
	Check( DrnTheme.Current == DrnTheme.Default && Game.Cookies.Store["drn.ui.v1"] == "nonsense", "a damaged saved palette shows the default and is not overwritten" );

	// Scale, compact, reduced motion, high contrast: saved per account and applied.
	bool Save( params (string Id, string Value)[] edits )
	{
		var draft = DrnPlayerSettings.Begin( () => true );
		var ok = edits.All( e => draft.Set( e.Id, e.Value ) ) && DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved;
		DrnPlayerSettings.Cancel( draft );
		RealTime.NowDouble += 1;
		return ok;
	}
	var panel = new Panel();
	StyleSheet applied2 = null;
	void Bind() { RealTime.NowDouble += 1; DrnThemeSheet.Bind( panel, ref applied2 ); }
	Bind();
	Check( DrnThemeSheet.MenuScale == 1f && panel.Classes.Count == 0 && panel.StyleSheet.All.Count == 1, "defaults: 100%, no preference classes, one theme sheet" );
	foreach ( var percent in new[] { "80", "95", "130", "100" } )
		Check( Save( ("appearance.scale", percent) ) && MathF.Abs( DrnThemeSheet.MenuScale - int.Parse( percent ) / 100f ) < 0.001f, $"interface scale {percent}%" );
	var probe = DrnPlayerSettings.Begin( () => true );
	Check( !probe.Set( "appearance.scale", "400" ) && !probe.Set( "appearance.compact", "maybe" ), "only the offered values are accepted" );
	DrnPlayerSettings.Cancel( probe );
	Check( DrnThemeSheet.Look == DrnMenuLook.Normal && Save( ("appearance.corners", "square"), ("appearance.menuOpacity", "85") ), "menu choices are saved" );
	Check( DrnThemeSheet.Look == new DrnMenuLook( 85, "square" ), "and read back for both menus" );
	Bind();
	Check( applied2 is not null && panel.StyleSheet.All.Count == 1 && Save( ("appearance.corners", "normal"), ("appearance.menuOpacity", "100") ), "one sheet with the choices, then reset" );
	Bind();
	foreach ( var (id, css) in new[] { ("appearance.compact", "drn-compact"), ("appearance.reducedMotion", "drn-reduced-motion"), ("appearance.highContrast", "drn-high-contrast") } )
	{
		var draft = DrnPlayerSettings.Begin( () => true );
		draft.Set( id, "on" ); Bind();
		var previewed = panel.Classes.Contains( css ) && !Game.Cookies.Store[DrnPlayerSettings.Key( me )].Contains( id + "=on" );
		DrnPlayerSettings.Cancel( draft ); Bind();
		var cancelled = !panel.Classes.Contains( css );
		Check( previewed && cancelled && Save( (id, "on") ), $"{id}: previewed without saving, undone by Cancel, saved by Apply" );
		Bind();
		Check( panel.Classes.Contains( css ), $"{id}: on puts {css} on a bound screen" );
	}
	Join( me + 1 ); Bind();
	Check( panel.Classes.Count == 0, "another account keeps its own choices" );
	Join( me ); Bind();
	Check( panel.Classes.Count == 3, "rejoining restores them" );
	var high = DrnThemeSheet.Css( DrnTheme.Default, true );
	var normal = DrnThemeSheet.Css( DrnTheme.Default );
	Check( high.Contains( $".drn-caption, .drn-muted {{ color: {DrnTheme.Default.Text}; }}" ) && !normal.Contains( $".drn-caption, .drn-muted {{ color: {DrnTheme.Default.Text}; }}" )
		&& high.Contains( ".drn-card, .drn-raised { border:" ) && !normal.Contains( ".drn-card, .drn-raised { border:" ) && panel.StyleSheet.All is [var sheet] && sheet.Key.EndsWith( "-hc" ),
		"high contrast: muted text becomes full text, cards are outlined, and the sheet on screen is the high-contrast one" );

	// What the stylesheets do with the classes.
	var components = Source( "Client/Interface/Theme/DrnComponents.scss" );
	Check( Regex.IsMatch( components, @"(?s)\.drn-compact \{[^@]*?\.drn-card, \.drn-raised \{ padding.*?\.drn-btn \{ min-height.*?\.drn-row \{ min-height" ), "compact tightens cards, buttons and rows" );

	var animated = new Dictionary<string, string>();
	var still = new HashSet<string>();
	foreach ( var file in Directory.EnumerateFiles( rp, "*.scss", SearchOption.AllDirectories ) )
	{
		var text = Regex.Replace( Regex.Replace( File.ReadAllText( file ), @"/\*.*?\*/", "", RegexOptions.Singleline ), @"(?m)//.*$", "" );
		var stack = new List<string>();
		var pending = "";
		foreach ( var ch in text )
		{
			if ( ch == '{' ) { stack.Add( pending.Trim() ); pending = ""; continue; }
			if ( ch is ';' or '}' )
			{
				var declaration = Regex.Match( pending.Trim(), @"^(transition|animation)\s*:\s*(.*)$", RegexOptions.Singleline );
				if ( declaration.Success && stack.Count > 0 )
					foreach ( var selector in stack[^1].Split( ',' ) )
					{
						var name = selector.Trim().Split( ' ' )[^1].TrimStart( '&' );
						if ( stack.Any( s => s.Contains( "drn-reduced-motion" ) ) && declaration.Groups[2].Value.Trim() == "none" )
							still.Add( name.Replace( ".drn-reduced-motion", "" ) is { Length: > 0 } n ? n : stack[0].Split( ' ' )[^1] );
						else if ( declaration.Groups[2].Value.Trim() != "none" ) animated[name] = Path.GetFileName( file );
					}
				pending = "";
				if ( ch == '}' && stack.Count > 0 ) stack.RemoveAt( stack.Count - 1 );
				continue;
			}
			pending += ch;
		}
	}
	var moving = animated.Where( a => !still.Contains( a.Key ) ).Select( a => $"{a.Value} {a.Key}" ).ToList();
	Check( animated.Count >= 8, "the animated elements were found: " + animated.Count );
	Check( moving.Count == 0, "reduced motion stops every transition and animation; still moving: " + string.Join( "; ", moving ) );

	// And every screen with something to stop is given the class.
	var missing = new[] { "Client/Interface/HUD/DrnPlayerHud", "Client/Interface/HUD/DrnNotices", "Client/Interface/Loading/DrnJoiningView" }
		.Where( stem => !Directory.EnumerateFiles( Path.Combine( rp, Path.GetDirectoryName( stem ) ), Path.GetFileName( stem ) + "*" )
			.Where( f => !f.EndsWith( ".scss" ) ).Any( f => File.ReadAllText( f ) is var s && (s.Contains( "\"drn-reduced-motion\"" ) || s.Contains( "DrnThemeSheet.Bind(" )) ) )
		.Select( Path.GetFileName ).ToList();
	Check( missing.Count == 0, "the HUD, notices, joining view and shortcut get the reduced-motion class; missing: " + string.Join( ", ", missing ) );

	// Who applies the interface scale.
	Check( new[] { "Client/Interface/Theme/DrnInterfaceScale.cs", "Client/Interface/Spawn/DrnSpawnRouter.cs", "Client/Interface/Startup/DrnPreJoinLook.cs" }
		.All( f => Source( f ).Contains( "DrnThemeSheet.MenuScale" ) ), "the menus, Q/C menus and pre-join screens apply the interface size" );
	foreach ( var (saved, size) in new[] { ("hud.scale=80", "80"), ("hud.scale=80;appearance.scale=115", "115"), ("hud.scale=100", "100"), ("appearance.scale=200", "130") } )
		Check( DrnSettingsState.TryParse( "1|1|" + saved, out var read ) && read.Get( "appearance.scale" ) == size, $"saved {saved} reads as {size}%" );

	Console.WriteLine( failed.Count == 0 ? $"Appearance passed {passed} checks" : $"{failed.Count} FAILED" );
	if ( failed.Count > 0 ) throw new Exception( string.Join( " | ", failed ) );
} );
