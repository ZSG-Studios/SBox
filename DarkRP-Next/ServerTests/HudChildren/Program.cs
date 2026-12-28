using System.Text.Json;
using System.Text.RegularExpressions;

return GuardedRunner.Run( RunChecks );

// U1-11: Sandbox's system.scene has 12 HUD children. DarkRP Next's drn_system.scene must account for each one:
// a service kept as it is, one of ours in its place (declared once and mounted), or removed by ruling.
// Scenes and source are read as saved; nothing here shows that any of it draws correctly when played.
void RunChecks()
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var repo = Directory.GetCurrentDirectory();
	while ( repo != null && !Directory.Exists( Path.Combine( repo, "Code", "Roleplay" ) ) ) repo = Path.GetDirectoryName( repo );
	Check( repo != null, "the repository root was found" );
	var roleplay = Path.Combine( repo, "Code", "Roleplay" );
	var scenes = Path.Combine( repo, "Assets", "scenes" );

	// The Hud object's children by name, each with its component types, and every enabled component in the scene.
	(Dictionary<string, string[]> Hud, HashSet<string> All) Read( string scene )
	{
		using var json = JsonDocument.Parse( File.ReadAllText( Path.Combine( scenes, scene ) ) );
		var hud = new Dictionary<string, string[]>();
		var all = new HashSet<string>();
		bool On( JsonElement e, string key ) => !e.TryGetProperty( key, out var v ) || v.GetBoolean();
		IEnumerable<JsonElement> Items( JsonElement e, string key ) => e.TryGetProperty( key, out var v ) ? v.EnumerateArray() : [];
		List<string> Walk( JsonElement node, bool parentOn )
		{
			var on = parentOn && On( node, "Enabled" );
			var types = Items( node, "Components" ).Where( c => on && On( c, "__enabled" ) ).Select( c => c.GetProperty( "__type" ).GetString() ).ToList();
			all.UnionWith( types );
			foreach ( var child in Items( node, "Children" ) )
			{
				var below = Walk( child, on );
				if ( node.GetProperty( "Name" ).GetString() == "Hud" ) hud.Add( child.GetProperty( "Name" ).GetString(), below.ToArray() );
				types.AddRange( below );
			}
			return types;
		}
		foreach ( var root in json.RootElement.GetProperty( "GameObjects" ).EnumerateArray() ) Walk( root, true );
		return (hud, all);
	}

	var stock = Read( "system.scene" );
	var ours = Read( "drn_system.scene" );

	// Child name, Sandbox's component, our type (null = none), the file that mounts it and the line that does.
	// Kept = Sandbox's own component stays in our scene.
	var table = new (string Child, string Stock, bool Kept, string Ours, string MountedIn, string Mount)[]
	{
		("Inventory", "Sandbox.Inventory", false, "DrnWeaponBar", "Client/Interface/HUD/DrnHudMount.Weapons.cs", @"AddChild<DrnWeaponBar>\(\)"),
		("SpawnMenu", "Sandbox.SpawnMenuHost", true, null, null, null),
		("Scoreboard", "Sandbox.UI.Scoreboard", false, "DrnScoreboard", "Client/Interface/Scoreboard/RosterShortcut.cs", @"AddComponent<DrnScoreboard>\(\)"),
		("Notices", "Sandbox.UI.Notices", true, "DrnNotices", "Client/Interface/HUD/DrnHudMount.World.cs", @"ReconcileHint\(ref notices,"),
		("CloudLoadRing", "Sandbox.CloudLoadRing", false, "DrnCloudActivity", null, null),
		("Vitals", "Sandbox.Vitals", false, "DrnPlayerHud", "Client/Interface/HUD/DrnHudMount.cs", @"AddComponent<DrnPlayerHud>\(\)"),
		("Drag Handler", "Sandbox.DragHandler", false, null, null, null),
		("Ownables", "Sandbox.OwnerLabel", false, null, null, null),
		("Kill Feed", "Sandbox.Feed", false, "DrnEliminations", "Client/Interface/HUD/DrnHudMount.Kills.cs", @"AddChild<DrnEliminations>\(\)"),
		("Tool Info", "Sandbox.ToolInfoPanel", false, "DrnToolGuide", "Client/Interface/HUD/DrnHudMount.World.cs", @"ReconcileHint\(ref toolGuide,"),
		("Builder Radial Menu", "Sandbox.BuilderRadialMenu", false, "DrnBuilderWheel", "Client/Interface/Spawn/DrnSpawnRouter.cs", @"AddChild<DrnBuilderWheel>\(\)"),
		("PressableHud", "Sandbox.PressableHud", false, "DrnUsePrompt", "Client/Interface/HUD/DrnHudMount.World.cs", @"ReconcileHint\(ref usePrompt,"),
	};

	Check( table.Length == 12 && stock.Hud.Count == 12, $"Sandbox's Hud has 12 children (found {stock.Hud.Count}); a new one from upstream needs a row here" );
	var source = Directory.EnumerateFiles( roleplay, "*.*", SearchOption.AllDirectories )
		.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) ).ToList();
	foreach ( var row in table )
	{
		Check( stock.Hud.TryGetValue( row.Child, out var types ) && types.Contains( row.Stock ), $"{row.Child}: Sandbox's scene holds {row.Stock}" );
		Check( ours.All.Contains( row.Stock ) == row.Kept, $"{row.Child}: {row.Stock} {(row.Kept ? "is kept" : "is gone")} in drn_system.scene" );
		if ( row.Ours == null ) continue;
		// Declared once: a .razor file of that name, or one class declaration (partials count once per type).
		var declared = source.Any( f => Path.GetFileName( f ) == row.Ours + ".razor"
			|| Regex.IsMatch( File.ReadAllText( f ), @"(?m)^\s*(public|internal)[\w\s]*\bclass " + row.Ours + @"\b" ) );
		Check( declared, $"{row.Child}: our {row.Ours} exists" );
		if ( row.MountedIn == null )
			Check( ours.All.Contains( "DarkRPNext.Client." + row.Ours ), $"{row.Child}: {row.Ours} is in drn_system.scene" );
		else
			Check( Regex.IsMatch( File.ReadAllText( Path.Combine( roleplay, row.MountedIn ) ), @"(?m)^(?!\s*//).*" + row.Mount ), $"{row.Child}: {row.Ours} is mounted by {row.MountedIn}" );
	}

	// The services that stay keep running in our scene, and the project loads it.
	foreach ( var type in new[] { "Sandbox.ScreenPanel", "Sandbox.HudLayer", "Sandbox.SpawnMenuHost", "Sandbox.UI.Notices" } )
		Check( ours.All.Contains( type ), "drn_system.scene keeps " + type );
	Check( File.ReadAllText( Directory.GetFiles( repo, "*.sbproj" ).Single() ).Contains( "scenes/drn_system.scene" ), "the project's system scene is drn_system.scene" );

	Console.WriteLine( $"Inherited HUD children passed {checks} checks: {table.Count( r => r.Kept )} kept, {table.Count( r => !r.Kept && r.Ours != null )} replaced, {table.Count( r => !r.Kept && r.Ours == null )} removed by ruling" );
}
