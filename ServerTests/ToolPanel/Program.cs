using System.Text.RegularExpressions;
using DarkRPNext.Client;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); checks++; }

	Check( DrnToolValues.Snap( 7.4f, 0, 10, 1 ) == 7, "whole step rounds" );
	Check( DrnToolValues.Snap( 99, 1, 256, 1 ) == 99 && DrnToolValues.Snap( 999, 1, 256, 1 ) == 256, "value stays in range" );
	Check( DrnToolValues.Snap( 13, 4, 64, 4 ) == 12 && DrnToolValues.Snap( 15, 4, 64, 4 ) == 16, "steps count from the minimum" );
	Check( DrnToolValues.Snap( 63, 0, 64, 10 ) == 60 && DrnToolValues.Snap( 64, 0, 64, 10 ) == 60, "a step never passes the maximum" );
	Check( DrnToolValues.Snap( float.NaN, 2, 8, 1 ) == 2 && DrnToolValues.At( float.NaN, 2, 8, 1 ) == 2, "not a number gives the minimum" );
	Check( DrnToolValues.At( 0, 1, 9, 0 ) == 1 && DrnToolValues.At( 0.5f, 1, 9, 0 ) == 5 && DrnToolValues.At( 2, 1, 9, 0 ) == 9, "track ends and middle" );
	Check( DrnToolValues.Fraction( 5, 1, 9 ) == 0.5f && DrnToolValues.Fraction( 5, 5, 5 ) == 0, "fill fraction" );
	Check( DrnToolValues.Text( 6, 1 ) == "6" && DrnToolValues.Text( 0.25f, 0 ) == "0.25", "value text" );
	Check( DrnToolValues.Fraction( 16, 4, 2048 ) > 0.2f && DrnToolValues.At( DrnToolValues.Fraction( 16, 4, 2048 ), 4, 2048, 4 ) == 16, "a wide range moves by ratio and comes back to the same value" );
	Check( DrnToolValues.At( 0, 4, 2048, 4 ) == 4 && DrnToolValues.At( 1, 4, 2048, 4 ) == 2048, "a wide range keeps its ends" );

	var root = AppContext.BaseDirectory;
	while ( !Directory.Exists( Path.Combine( root, "Code", "Weapons" ) ) ) root = Path.GetDirectoryName( root );
	var spawn = Path.Combine( root, "Code", "Roleplay", "Client", "Interface", "Spawn" );
	string Read( string name ) => File.ReadAllText( Path.Combine( spawn, name ) );
	var sheet = Read( "DrnToolSheet.razor" );

	// Every [Property] of an allowed tool is a type the sheet draws itself; a new one fails here instead of showing Sandbox's control.
	var tools = Directory.GetFiles( Path.Combine( root, "Code", "Weapons", "ToolGun", "Modes" ), "*Tool*.cs", SearchOption.AllDirectories )
		.Where( f => Regex.IsMatch( Path.GetFileName( f ), "^(BuilderTool|RemoverTool|ColourTool|MaterialTool|NoCollideTool|BaseConstraintToolMode)" ) ).ToList();
	Check( tools.Count >= 5, "the allowed tools' sources were found" );
	var members = tools.SelectMany( f => Regex.Matches( File.ReadAllText( f ), @"\[Property\b(?<attributes>[^\n]*)\]\s*\r?\n\s*public (?<type>[\w.]+) (?<name>\w+)" ) ).ToList();
	Check( members.Count >= 10, "their settings were found" );
	foreach ( var m in members )
	{
		var type = m.Groups["type"].Value;
		var attributes = m.Groups["attributes"].Value;
		var drawn = type is "bool" or "Color" || type.EndsWith( "Shape" )
			|| type is "float" or "int" && attributes.Contains( "Range(" )
			|| type == "string" && Regex.IsMatch( attributes, "Extension = \"(material|surface)\"" );
		Check( drawn, $"no DarkRP Next control for {m.Groups["name"].Value} ({type})" );
	}
	foreach ( var needed in new[] { "Resources( extension )", "typeof( bool )", "IsEnum", "DrnToolSlider", "DrnColorPicker", "\"surface\"", "\"material\"", "IsMethod", "InspectorVisibilityAttribute", "EnabledIfAttribute", "ICustomSettingsSheet", "SaveCookies" } )
		Check( sheet.Contains( needed ), "the sheet handles " + needed );

	var panel = Read( "DrnToolPanel.razor" );
	foreach ( var gone in new[] { "UIGroupedList", "UISettingsPane", "ToolPresetBar", "UISheetRow" } )
		Check( !panel.Contains( "<" + gone ) && !sheet.Contains( "<" + gone ), "Sandbox's " + gone + " is not reused" );
	Check( panel.Contains( "DrnSpawnTools.Approved" ) && panel.Contains( "DrnSpawnTools.Select" ), "tools are listed and chosen through the city's list" );
	Check( Read( "DrnToolPanelMount.cs" ).Contains( "DisplayMode.None" ), "Sandbox's tool list and pane are hidden" );

	var utility = Read( "DrnCleanupPanel.razor" );
	var pages = Read( "DrnUtilityPanel.razor" );
	Check( pages.Contains( "DrnSpawnHooks.Allows( \"utility\"" ) && pages.Contains( "SafeguardUtilityPage" ) && pages.Contains( "DrnBuildingUtility" ), "the settings tab holds the DarkRP and Safeguard pages" );
	Check( !pages.Contains( "CleanupPage" ), "cleanup is not in Utilities" );
	Check( utility.Contains( "DrnSpawnHooks.Allows( \"utility\"" ), "utility pages pass the same filter" );
	Check( utility.Contains( "<DrnCleanupView" ) && utility.Contains( "<DrnUndoView" ), "clean up and undo are one view" );
	Check( !utility.Contains( "DrnBuildingUtility" ) && !utility.Contains( "Safeguard" ), "the Cleanup tab holds cleanup only" );
	Check( !utility.Contains( "<UIGroupedList" ) && !utility.Contains( "<UISettingsPane" ), "Sandbox's utility list and pane are not reused" );
	Check( Read( "DrnCleanupView.razor" ).Contains( "if ( confirming ) CleanupSystem.RpcCleanUpMine();" ), "clean up takes two presses" );
	Check( Read( "DrnUndoView.razor" ).Contains( "HistoryUpdated -= Updated" ), "the undo view stops listening" );
	var mount = Read( "DrnToolPanelMount.cs" );
	Check( !Read( "DrnSpawnTools.cs" ).Contains( "type?.Description" ), "tool descriptions are player text, not the script's doc comment" );
	Check( mount.Contains( "AddTab( \"Cleanup\"" ), "cleanup has its own tab" );
	Check( mount.Contains( "Sandbox.UtilityTab, DrnUtilityPanel" ), "the utility tab is replaced too" );
	Check( mount.Contains( "DrnSpawnHooks.Allows( \"tab\", tab )" ) && mount.Contains( "catch ( Exception e )" ) && mount.Contains( "could not make the menu tab" ), "a tab the mount adds itself later obeys the tab rules, and one that throws there is logged and left out (not Sandbox's own first pass)" );
	Check( mount.Contains( "DrnStaffAdminAccess.Has( DrnStaffCapability.Settings )" ) && mount.Contains( "settings.Style.Display = allowed ? null : DisplayMode.None" ), "only staff with live settings see the settings tab" );
	Check( mount.Contains( "bar.SelectedTab == settings" ) && mount.Contains( "nameof( DrnCleanupPanel ), nameof( Sandbox.UtilityTab )];" ) && mount.Contains( "bar.SetChildIndex( tab, place )" ), "nobody is left on a hidden tab, and the settings tab is last" );

	Check( Read( "DrnBuilderWheel.razor.scss" ).Contains( "&.idle { width: 0; height: 0; }" ) && Read( "DrnBuilderWheel.razor" ).Contains( "SetClass( \"idle\"" ), "the closed wheel covers no part of the HUD" );

	Check( new[] { "DrnToolPanel.razor", "DrnUtilityPanel.razor" }.All( f => Read( f ).Contains( "<root class=\"drn-surface\">" ) ), "no gap between the halves shows the world" );

	var card = Read( "DrnObjectCard.razor" );
	Check( System.Text.RegularExpressions.Regex.Matches( card, "<Label class=\"drn-caption (group|drn-muted hint)\"" ).Count == System.Text.RegularExpressions.Regex.Matches( card, "<div class=\"line\">\\s*<Label class=\"drn-caption (group|drn-muted hint)\"" ).Count,
		"no Label sits directly in the card's scrolling list (the engine scrolls the list to it)" );
	Check( Read( "DrnObjectCard.razor.cs" ).Contains( "list.ScrollOffset = 0;" ), "a new object starts at the top of the card" );

	int Layer( string file, string rule ) => int.Parse( System.Text.RegularExpressions.Regex.Match( Read( file ), "(?m)^" + rule + @" \{[^}]*?z-index: (\d+);" ).Groups[1].Value );
	Check( Layer( "DrnSpawnHide.scss", "DrnPickLayer" ) > 100 && Layer( "DrnObjectCard.razor.scss", "DrnObjectCard" ) > Layer( "DrnSpawnHide.scss", "DrnPickLayer" ),
		"the C pick layer and card sit above Sandbox's inspector canvas" );

	Console.WriteLine( $"ToolPanel passed {checks} checks: {members.Count} tool settings." );
} );
