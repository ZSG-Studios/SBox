// U3-55: HUD visibility preferences, passive elements take no input, no dependence on inherited panels.
using System.Text.RegularExpressions;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	string At( string folder ) => Path.Combine( AppContext.BaseDirectory, folder );
	string Other( string name ) => File.ReadAllText( Path.Combine( At( "other" ), name ) );
	var hud = Directory.GetFiles( At( "hud" ) ).ToDictionary( f => Path.GetFileName( f ), File.ReadAllText );
	Check( hud.ContainsKey( "DrnPlayerHud.razor" ) && hud.ContainsKey( "DrnAmmo.razor" ) && hud.ContainsKey( "DrnUsePrompt.razor" ), "the HUD sources are here" );

	// ---- No input in play. Three panels may take it, each only for a reason.
	bool Takes( string s ) => Regex.IsMatch( s, @"pointer-events\s*:\s*(all|auto)\b|PointerEvents\.All|@on\w+\s*=|\bOnClick\s*\(|\bOnMouse\w+\s*\(|AcceptsFocus\s*=\s*true" );
	var takers = hud.Where( f => Takes( f.Value ) ).Select( f => f.Key ).OrderBy( n => n ).ToList();
	Check( takers.SequenceEqual( new[] { "DrnChatBox.razor", "DrnChatBox.razor.scss", "DrnDownedCard.razor", "DrnWeaponBar.razor" } ), "only the chat box, the downed card and the hotbar may take input, got: " + string.Join( " ", takers ) );
	// It replaces the stock chat box: its buttons exist only while it is open.
	var chat = hud["DrnChatBox.razor"];
	Check( chat.Contains( "SetClass( \"open\", open );" ) && Regex.Matches( chat, "@onmousedown" ).Count == 2 && Regex.Matches( chat, @"@if \( open \)" ).Count >= 3, "the chat box is clickable only while open" );
	Check( hud["DrnDownedCard.razor"].Contains( "Style.PointerEvents = state is { Downed: true } ? PointerEvents.All : PointerEvents.None;" ), "the downed card takes input only while downed" );
	var bar = hud["DrnWeaponBar.razor"];
	Check( bar.Contains( "var events = interactive ? \"all\" : \"none\";" ) && bar.Contains( "var canSwitch = interactive && " ), "hotbar clicks depend on interactive" );
	Check( Regex.Matches( bar, @"\binteractive\s*=(?!=)" ).Count == 1 && bar.Contains( "interactive = pointer;" ), "interactive has one source" );
	Check( hud["DrnHudMount.Weapons.cs"].Contains( "var nextPointer = width >= NaturalBarWidth && Mouse.Active && !awaitRelease;" ), "and that needs a cursor on screen" );

	// ---- Every HUD setting has a reader in the HUD.
	var model = Other( "DrnPlayerSettings.Model.cs" );
	var ids = Regex.Matches( model, "\"(hud\\.\\w+)\"" ).Select( m => m.Groups[1].Value ).Distinct().Where( id => id != "hud.scale" ).ToList(); // retired, only read past
	Check( ids.Count >= 5, "the HUD settings were found" );
	var choices = new Dictionary<string, string> { ["hud.portrait"] = "HidePortrait", ["hud.wallet"] = "HideWallet", ["hud.salary"] = "HideSalary" };
	foreach ( var id in ids )
		if ( choices.TryGetValue( id, out var option ) )
			Check( hud.Any( f => f.Key != "DrnHudChoices.cs" && f.Value.Contains( "Option." + option ) )
				|| hud["DrnHudChoices.cs"].Split( "partial class DrnPlayerHud" ).Last().Contains( "Option." + option ), id + " changes the HUD" );
		else
			Check( hud.Values.Any( s => s.Contains( $"\"{id}\"" ) ), id + " is read by the HUD" );

	// ---- No inherited panel: the scene the game mounts has none of Sandbox's HUD.
	Check( Other( "darkrp_next.sbproj" ).Contains( "\"SystemScene\": \"scenes/drn_system.scene\"" ), "the game mounts drn_system.scene" );
	var types = Regex.Matches( Other( "drn_system.scene" ), "\"__type\"\\s*:\\s*\"([^\"]+)\"" ).Select( m => m.Groups[1].Value ).ToList();
	Check( types.Contains( "Sandbox.HudLayer" ), "the system scene was read" );
	var stock = types.Where( t => Regex.IsMatch( t, @"\b(Vitals|Feed|PressableHud|ToolInfoPanel|InventoryPanel|OwnerLabel|Chat|Voices|Scoreboard|Hud)$" ) ).ToList();
	Check( stock.Count == 0, "no Sandbox HUD panel in the system scene: " + string.Join( " ", stock ) );

	Console.WriteLine( $"HudPassive passed {checks} checks." );
} );
