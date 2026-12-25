// U6-34: no stock Sandbox HUD part reaches a player unanswered.
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DarkRPNext.Client;
using Nameplate = Sandbox.UI.Nameplate;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	var game = Path.Combine( AppContext.BaseDirectory, "game" );

	// ---- Every stock panel that asks the HUD whether it may draw, and what answers for it ----
	// "unmounted": no scene or prefab the game loads carries it. "disabled": DarkRP Next switches it off. "vetoed": hidden
	// while ours is away. "tools": drawn by a weapon or tool; the DarkRP HUD decides through the crosshair veto.
	var answers = new Dictionary<string, string>
	{
		["Feed"] = "unmounted", ["Inventory"] = "unmounted", ["OwnerLabel"] = "unmounted", ["PressableHud"] = "unmounted",
		["Scoreboard"] = "unmounted", ["ToolInfoPanel"] = "unmounted", ["BuilderRadialMenu"] = "unmounted",
		["CloudLoadRing"] = "unmounted", ["PickupFeed"] = "unmounted", ["Vitals"] = "unmounted",
		["Nameplate"] = "disabled", ["Notices"] = "vetoed",
		["BaseSandboxWeapon"] = "tools", ["Physgun"] = "tools", ["Toolgun"] = "tools",
	};
	var code = Path.Combine( game, "code" );
	var asking = Directory.EnumerateFiles( code, "*.*", SearchOption.AllDirectories )
		.Where( f => Regex.IsMatch( File.ReadAllText( f ), @"Hud\.IsVisible\(\s*HudElement\." ) )
		.Select( f => Path.GetFileName( f ).Split( '.' )[0] ).Where( name => name != "HUD" ).Distinct().Order().ToArray();
	var unknown = asking.Except( answers.Keys ).ToArray();
	Check( unknown.Length == 0, "a stock HUD part nobody answers for: " + string.Join( ", ", unknown ) );
	var gone = answers.Keys.Except( asking ).ToArray();
	Check( gone.Length == 0, "no longer a stock HUD part, take it off the list: " + string.Join( ", ", gone ) );

	// ---- What the loaded scenes and every prefab mount ----
	var project = JsonNode.Parse( File.ReadAllText( Path.Combine( game, "darkrp_next.sbproj" ) ) )["Metadata"];
	var assets = Path.Combine( game, "assets" );
	var loaded = new[] { "MenuScene", "StartupScene", "SystemScene" }.Select( key => (string)project[key] ).Distinct()
		.Select( scene => Path.Combine( assets, scene ) )
		.Concat( Directory.EnumerateFiles( assets, "*.prefab", SearchOption.AllDirectories ) ).ToArray();
	Check( loaded.Length > 3, "the loaded scenes and prefabs were found" );
	var mounted = new HashSet<string>();
	foreach ( var file in loaded )
		foreach ( Match type in Regex.Matches( File.ReadAllText( file ), "\"__type\"\\s*:\\s*\"Sandbox\\.(?:UI\\.)?([A-Za-z]+)\"" ) )
			if ( answers.ContainsKey( type.Groups[1].Value ) ) mounted.Add( type.Groups[1].Value );
	foreach ( var (part, answer) in answers.Where( a => a.Value != "tools" ) )
		Check( mounted.Contains( part ) == (answer != "unmounted"), $"{part} is {(answer == "unmounted" ? "not mounted" : "mounted and " + answer)}" );
	Check( mounted.SetEquals( new[] { "Nameplate", "Notices" } ), "only the nameplate and the notice stack are mounted: " + string.Join( ", ", mounted ) );

	// ---- The nameplate switch ----
	var scene = new Scene();
	var world = new GameObject();
	var player = new Player();
	var stock = new Nameplate { Player = player, GameObject = world };
	scene.Components.Add( stock );
	var type_ = typeof( DrnNameplate ).Assembly.GetType( "DarkRPNext.Client.DrnNameplateMount" );
	var system = Activator.CreateInstance( type_, scene );
	var replace = type_.GetMethod( "Replace", BindingFlags.NonPublic | BindingFlags.Instance );
	void Update() => replace.Invoke( system, null );
	Update();
	var ours = world.Components.All.OfType<DrnNameplate>().ToArray();
	Check( !stock.Enabled && ours.Length == 1 && ours[0].Enabled && ReferenceEquals( ours[0].Player, player ), "the stock nameplate is off and ours is on for that player" );
	stock.Enabled = true;
	Update();
	Check( !stock.Enabled && world.Components.All.OfType<DrnNameplate>().Count() == 1, "switched back on, it goes off again without a second copy of ours" );

	// ---- The scene-wide veto, for when the DarkRP HUD is not up ----
	var veto = (IHudEvents)new DrnHudVeto { Scene = scene };
	HudElement Hidden( HudElement before = HudElement.None )
	{
		veto.OnHudVisibility( ref before );
		return before;
	}
	Check( Hidden() == (HudElement.Notices | HudElement.Crosshair | HudElement.OwnerLabel), "before the HUD is up: notices, reticles and the owner label are hidden" );
	DrnNotices.Presenting = true;
	var hud = new DrnPlayerHud();
	scene.Components.Add( hud );
	Check( Hidden() == HudElement.OwnerLabel, "with the DarkRP HUD up only the stock owner label stays hidden" );
	hud.Active = false;
	Check( Hidden().HasFlag( HudElement.Crosshair ), "a disabled HUD hides the reticle again" );
	Check( Hidden( HudElement.Notices ).HasFlag( HudElement.Notices ), "another listener's veto is never cleared" );

	Console.WriteLine( $"StockHud passed {checks} checks" );
} );
