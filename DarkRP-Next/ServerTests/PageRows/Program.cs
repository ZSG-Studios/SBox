using System.Text.RegularExpressions;
using System.Text.Json;
using DarkRPNext.Client;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	// U1-05: the system scene, read as saved. Not that any of it works when played.
	using var scene = JsonDocument.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "drn_system.scene" ) ) );
	var components = new List<(string Object, string Type, bool Enabled)>();
	void Walk( JsonElement node )
	{
		var name = node.GetProperty( "Name" ).GetString();
		var on = !node.TryGetProperty( "Enabled", out var e ) || e.GetBoolean();
		if ( node.TryGetProperty( "Components", out var list ) )
			foreach ( var c in list.EnumerateArray() )
				components.Add( (name, c.GetProperty( "__type" ).GetString(), on && (!c.TryGetProperty( "__enabled", out var ce ) || ce.GetBoolean())) );
		if ( node.TryGetProperty( "Children", out var children ) )
			foreach ( var child in children.EnumerateArray() ) Walk( child );
	}
	foreach ( var root in scene.RootElement.GetProperty( "GameObjects" ).EnumerateArray() ) Walk( root );

	foreach ( var type in new[] { "Sandbox.CameraComponent", "Sandbox.Tonemapping", "Sandbox.ScreenPanel", "Sandbox.HudLayer", "Sandbox.SpawnMenuHost", "Sandbox.UI.Notices" } )
		Check( components.Any( c => c.Type == type && c.Enabled ), "the system scene has an enabled " + type );
	Check( components.All( c => c.Type != "Sandbox.DragHandler" ), "Sandbox's DragHandler stays removed (Rulings 2026-12-18)" );

	// U1-31: the draft the Settings page edits. Nothing is saved until Apply.
	var draft = new DrnSettingsDraft( DrnSettingsState.Empty );
	const string motion = "appearance.reducedMotion", contrast = "appearance.highContrast";
	Check( !draft.Dirty && !draft.CanUndo && draft.Value( motion ) == "off", "a new draft shows the defaults and has nothing to apply or undo" );
	Check( draft.Set( motion, "on" ) && draft.Value( motion ) == "on" && draft.Saved.Get( motion ) == "off" && draft.Dirty, "an edit previews without changing the saved value" );
	Check( !draft.Set( motion, "sideways" ) && draft.Value( motion ) == "on", "a value the setting does not accept is refused" );
	draft.Set( contrast, "on" );
	Check( draft.Undo() && draft.Value( contrast ) == "off" && draft.Value( motion ) == "on", "Undo takes back one edit" );
	draft.Discard();
	Check( !draft.Dirty && !draft.CanUndo && draft.Value( motion ) == "off", "Discard drops every edit" );
	draft.Set( motion, "on" );
	draft.Set( "hud.wallet", "off" );
	var hud = draft.Value( "hud.wallet" );
	draft.Reset( DrnSettingGroup.Appearance );
	Check( draft.Value( motion ) == "off" && draft.Value( "hud.wallet" ) == hud, "Reset on a tab leaves the other tabs' edits" );
	Check( draft.Undo() && draft.Value( motion ) == "on", "a Reset can be undone" );

	// U1-07, U5-16: what SandboxUiChecks does not cover: retired screens stay gone, and prefabs mount no UI but the
	// player's Sandbox nameplate, which our mount switches off.
	var repo = Directory.GetCurrentDirectory();
	while ( repo != null && !Directory.Exists( Path.Combine( repo, "Code", "Roleplay" ) ) ) repo = Path.GetDirectoryName( repo );
	Check( repo != null, "the repository root was found" );
	var roleplay = Path.Combine( repo, "Code", "Roleplay" );
	const string retired = @"CityHelp\w*|AppearanceEditor|AppearanceRecall|DrnFirstSteps";
	var back = Directory.EnumerateFiles( roleplay, "*.*", SearchOption.AllDirectories ).Where( f => (f.EndsWith( ".cs" ) || f.EndsWith( ".razor" )) && Path.GetFileName( f ).Contains( "Dev", StringComparison.Ordinal ) )
		.Where( f => Regex.IsMatch( Path.GetFileName( f ), "^(" + retired + @")\." )
			|| Regex.IsMatch( File.ReadAllText( f ), @"(?m)^(?![ \t]*//).*\b(class|record|struct)[ \t]+(" + retired + @")\b" ) )
		.Select( Path.GetFileName ).ToList();
	Check( back.Count == 0, "no retired screen is declared again: " + string.Join( ", ", back ) );
	var mounted = Directory.EnumerateFiles( Path.Combine( repo, "Assets" ), "*.prefab", SearchOption.AllDirectories )
		.SelectMany( f => Regex.Matches( File.ReadAllText( f ), "\"__type\"\\s*:\\s*\"([^\"]*(?:ScreenPanel|WorldPanel|Hud|Menu|Scoreboard|Vitals|Notices|Overlay|Panel|Nameplate))\"" )
			.Select( m => Path.GetFileName( f ) + ": " + m.Groups[1].Value ) )
		.OrderBy( x => x, StringComparer.Ordinal ).ToList();
	Check( mounted.SequenceEqual( new[] { "player.prefab: Sandbox.UI.Nameplate", "player.prefab: Sandbox.WorldPanel" } ),
		"prefabs mount only the player's nameplate UI: " + string.Join( "; ", mounted ) );
	Check( File.ReadAllText( Path.Combine( roleplay, "Client", "Interface", "RosterWorld", "DrnNameplateMount.cs" ) ).Contains( "if ( stock.Enabled ) stock.Enabled = false;" ),
		"Sandbox's nameplate is switched off and ours drawn instead" );

	// U1-44: every Home shortcut goes to a rail id that is always shown, through the callback the rail pages use.
	var home = File.ReadAllText( Path.Combine( roleplay, "Client", "Interface", "Pages", "Home", "DrnHomePage.razor" ) );
	var shell = File.ReadAllText( Path.Combine( roleplay, "Client", "DrnMenuShell.Shell.cs" ) );
	var rail = Regex.Matches( Regex.Match( shell, @"ShellIds\s*=[^\[]*\[([^\]]*)\]" ).Groups[1].Value, "\"([a-z]+)\"" ).Select( m => m.Groups[1].Value ).ToHashSet();
	var routes = Regex.Matches( home, "(?:new\\(|Go\\()\\s*\"([a-z]+)\"" ).Select( m => m.Groups[1].Value ).Distinct().ToList();
	Check( rail.Count >= 14 && routes.Count >= 5 && routes.All( rail.Contains ), "every Home shortcut is a rail destination: " + string.Join( ",", routes ) );
	Check( !routes.Intersect( new[] { "business", "services", "party", "messages" } ).Any(), "no Home shortcut points at a page the rail can hide" );
	Check( File.ReadAllText( Path.Combine( roleplay, "Client", "DrnMenuShell.razor" ) ).Contains( "PageId=\"home\" Navigate=@navigate" ), "Home uses the rail pages' own navigation" );

	// U1-08: stand-in data only exists behind the dev gate (DevSession proves the gate is shut outside the editor).
	var elsewhere = new Dictionary<string, string>
	{
		["DrnAtmScreen.Dev.cs"] = "DrnDevPageState.For(", ["DrnPropertyPage.Dev.cs"] = "DrnDevPageState.For(",
		["GameManager.Business.DevApplications.cs"] = "", ["GameManager.Business.DevContracts.cs"] = ""
	};
	var ungated = Directory.EnumerateFiles( roleplay, "*Dev*.*", SearchOption.AllDirectories ).Where( f => (f.EndsWith( ".cs" ) || f.EndsWith( ".razor" )) && Path.GetFileName( f ).Contains( "Dev", StringComparison.Ordinal ) )
		.Where( f =>
		{
			var text = File.ReadAllText( f );
			if ( Regex.IsMatch( text, @"DrnDevSession\.(Active|Enabled)|DevSessionFor\(|Application\.IsEditor|[Ss]cene\.IsEditor" ) ) return false;
			return !elsewhere.TryGetValue( Path.GetFileName( f ), out var gate ) || !text.Contains( gate );
		} ).Select( Path.GetFileName ).ToList();
	Check( ungated.Count == 0, "every stand-in file is behind the dev gate: " + string.Join( ", ", ungated ) );
	Check( Regex.IsMatch( File.ReadAllText( Path.Combine( roleplay, "Client", "Interface", "Theme", "DrnDevPageState.cs" ) is var p && File.Exists( p ) ? p
		: Directory.EnumerateFiles( roleplay, "DrnDevPageState.cs", SearchOption.AllDirectories ).First() ), @"DrnDevSession\.Active" ), "forced page states need the dev session" );
	var business = File.ReadAllText( Directory.EnumerateFiles( roleplay, "GameManager.Business.Dev.cs", SearchOption.AllDirectories ).First() );
	Check( business.Contains( "DevApplicationRows(" ) && business.Contains( "DevContractRows(" ) && Regex.IsMatch( business, @"DrnDevSession\.Active|DevSessionFor\(" ), "business stand-ins are called from the gated file" );

	Console.WriteLine( $"Page rows passed {checks} checks" );
}
