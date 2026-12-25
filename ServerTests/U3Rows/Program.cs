// U3-17: admin tools only in the permission-aware staff section. U3-18: no Dupes or Entities page in Q, and saved
// creations are left alone. U3-27: Q and C hold, toggle and pin still work as Sandbox's menu host does them.
using System.Text.RegularExpressions;
using Sandbox.UI;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	var code = Path.Combine( AppContext.BaseDirectory, "code" );
	string Read( string path ) => File.ReadAllText( Path.Combine( code, path ) );
	var all = Directory.GetFiles( code, "*", SearchOption.AllDirectories )
		.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) ).Select( f => (Name: Path.GetRelativePath( code, f ).Replace( '\\', '/' ), Text: File.ReadAllText( f )) ).ToList();
	string Who( IEnumerable<(string Name, string Text)> files ) => string.Join( ", ", files.Select( f => f.Name ) );
	Check( all.Count > 500, "the game's sources were copied next to the test" );

	// Every page type Q could be offered, admin ones included.
	Game.TypeLibrary.Types = typeof( PropsPage ).Assembly.GetTypes()
		.Where( t => typeof( ISpawnMenuTab ).IsAssignableFrom( t ) && !t.IsInterface || typeof( UtilityPage ).IsAssignableFrom( t ) && t != typeof( UtilityPage ) )
		.Select( t => new TypeDescription { TargetType = t } ).ToList();

	// U3-18
	var tabs = new TabPanel();
	tabs.PopulateTabs<ISpawnMenuTab>();
	var shown = tabs.Added.Select( p => p.GetType().Name ).OrderBy( n => n ).ToArray();
	// Sandbox makes a tab for every page type; our mount takes away all but ours, on both halves.
	Check( Game.TypeLibrary.Types.Any( t => t.TargetType == typeof( DupesPage ) ) && shown.Contains( "DupesPage" ), "U3-18 Sandbox offers every page" );
	var spawn = new TabPanel();
	spawn.PopulateTabs<ISpawnMenuTab>();
	Mount.Spawn( spawn.TabBar );
	Mount.RemoveOthers( tabs.TabBar );
	string[] Left( TabPanel panel ) => panel.TabBar.Tabs.Select( t => t.UserData.GetType().Name ).OrderBy( n => n ).ToArray();
	Check( Left( spawn ).SequenceEqual( ["PropsPage"] ) && Left( tabs ).SequenceEqual( ["ToolsTab", "UtilityTab"] ),
		"U3-18 offered every page, Q keeps Props, Tools and Utilities only: " + string.Join( ",", Left( spawn ).Concat( Left( tabs ) ) ) );
	var props = Read( "UI/SpawnMenu/Props/PropsPage.cs" );
	Check( !Regex.IsMatch( props, "Dupe|Entit", RegexOptions.IgnoreCase ), "U3-18 the Props page has no Dupes or Entities entry" );
	var openers = all.Where( f => !f.Name.StartsWith( "UI/SpawnMenu/Dupes/" ) && Regex.IsMatch( f.Text, @"\b(DupesPage|DupesLocal|LocalDupeIcon|EntityPage)\b" )
		&& !f.Name.StartsWith( "UI/SpawnMenu/Ents/" ) ).ToList();
	Check( openers.All( f => f.Name == "UI/SpawnMenu/ToolsTab.razor" ) && !Regex.IsMatch( Read( "UI/SpawnMenu/ToolsTab.razor" ), @"\b(DupesPage|LocalDupeIcon|EntityPage)\b" ), "U3-18 nothing else creates them, bar the duplicator tool's own panel: " + Who( openers ) );
	// That panel needs the duplicator selected, and no rule allows it.
	var toolsTab = Read( "UI/SpawnMenu/ToolsTab.razor" );
	Check( !DarkRPNext.DrnToolPolicy.Allows( "DuplicatorTool" ) && Read( "Roleplay/Client/Interface/Spawn/DrnSpawnHide.scss" ).Contains( "ToolsTab > UIGroupedList, ToolsTab > UISettingsPane," ) && Read( "Roleplay/Client/Interface/Spawn/DrnToolPanelMount.cs" ).Contains( "child.Style.Display = DisplayMode.None;" )
		&& Read( "Roleplay/Client/Interface/Spawn/DrnSpawnTools.cs" ).Contains( "DrnToolPolicy.Allows( mode ) && (" ), "U3-18 the duplicator is not listed, and Sandbox's tool pane is covered" );
	// Saved creations are Storage entries of type "dupe". Only these files delete a stored entry: the Dupes page button,
	// and two that look up their own kind (spawnlists, saves). Only the duplicator tool creates a "dupe" entry.
	var deleting = all.Where( f => Regex.IsMatch( f.Text, @"Storage\." ) && Regex.IsMatch( f.Text, @"(\bentry|\bContent|FindPublication\( fileName \)\??)\.Delete\(\)" ) ).Select( f => f.Name ).OrderBy( n => n, StringComparer.Ordinal ).ToArray();
	Check( deleting.SequenceEqual( ["UI/SpawnMenu/Dupes/LocalDupeIcon.razor", "UI/SpawnMenu/SaveMenu.razor", "UI/SpawnMenu/Spawnlists/SpawnlistData.cs"] ), "U3-18 stored entries are deleted only here: " + string.Join( ",", deleting ) );
	Check( new[] { "UI/SpawnMenu/SaveMenu.razor", "UI/SpawnMenu/Spawnlists/SpawnlistData.cs" }.All( p => !Regex.IsMatch( Read( p ), @"(GetAll|CreateEntry)\( *""dupe""" ) ), "U3-18 the other two never look up a saved creation" );
	var creating = all.Where( f => Regex.IsMatch( f.Text, @"CreateEntry\( *""dupe""" ) ).ToList();
	Check( creating.Count == 1 && creating[0].Name.EndsWith( "/DuplicatorTool.cs" ), "U3-18 only the unselectable duplicator writes one: " + Who( creating ) );
	Check( !all.Any( f => f.Name.StartsWith( "Roleplay/" ) && Regex.IsMatch( f.Text, @"(?<![\w.])Storage\." ) ), "U3-18 DarkRP Next never touches saved files" );

	// U3-17
	// Sandbox's own utility list is covered; our settings tab lists only our pages and Safeguard's.
	var pages = UtilityList.Types().Select( t => t.TargetType.Name ).ToArray();
	Check( pages.Order().SequenceEqual( ["DrnAddonSettingsPage", "DrnBuildingUtility"] )
		// The one admin page: shown only to staff who may change live settings, and the host asks again.
		&& Read( "Roleplay/Client/Interface/Spawn/DrnAddonSettingsPage.razor" ).Contains( "IsPageVisible() => DrnStaffAdminAccess.Has( DrnStaffCapability.Settings );" )
		&& Read( "Roleplay/Modules/Moderation/Server/DrnStaffAdmin.AddonSettings.Server.cs" ).Contains( "if ( !Require( caller, request, DrnStaffCapability.Settings, op, first ) ) return;" )
		&& Read( "Roleplay/Client/Interface/Spawn/DrnSpawnHide.scss" ).Contains( "UtilityTab > UIGroupedList, UtilityTab > UISettingsPane {" ),
		"U3-17 offered every utility page, Q lists ours and one admin page gated by rank: " + string.Join( ",", pages ) );
	var admin = @"RpcCleanUpAll|RpcCleanUpTarget|ServerSettings\.|BanSystem|Permissions\.";
	var mine = new[] { "Roleplay/Client/Interface/Spawn/DrnCleanupView.razor", "Roleplay/Client/Interface/Spawn/DrnUndoView.razor", "Roleplay/Client/Interface/Build/DrnBuildingUtility.razor", "Roleplay/Client/Interface/Build/DrnBuildingUtility.razor.cs" };
	Check( mine.All( p => !Regex.IsMatch( Read( p ), admin ) ) && Read( mine[0] ).Contains( "RpcCleanUpMine" ), "U3-17 the listed pages and our building page hold the player's own tools only" );
	var calls = all.Where( f => f.Name.StartsWith( "Roleplay/Client/" ) && Regex.IsMatch( f.Text, @"RpcCleanUpAll|RpcCleanUpTarget|ServerSettings\.Set|BanSystem\." ) ).ToList();
	Check( calls.Count == 0, "U3-17 no DarkRP Next page calls Sandbox's admin cleanup, settings or bans: " + Who( calls ) );
	var router = Read( "Roleplay/Client/Interface/Spawn/DrnSpawnRouter.cs" );
	Check( router.Contains( "if ( child.HasClass( \"settings-bar\" ) ) Hide( child );" ), "U3-17 the C menu's Sandbox admin bar is hidden" );
	var cleanup = Read( "Cleanup/CleanupSystem.cs" );
	Check( Regex.Matches( cleanup, @"static void RpcCleanUp(All|Target)\([^)]*\)\s*\{\s*if \( !Permissions\.Has\( Rpc\.Caller, Permissions\.Admin \) \) return;" ).Count == 2,
		"U3-17 the host refuses the admin cleanups without the permission (behaviour: ServerTests/Cleanup)" );

	// The staff tab follows what the host says, and only that.
	var desk = Read( "Roleplay/Modules/Moderation/Client/DrnReportsPage.razor" );
	Check( desk.Contains( "DrnStaffAdminAccess.CanOpen ? [.. SectionTabs, AdminTab] : SectionTabs" ) && desk.Contains( "section == \"admin\" && DrnStaffAdminAccess.CanOpen" ),
		"U3-17 the Staff admin tab and its page both wait for CanOpen" );
	Connection.Local = new Connection();
	Check( !DrnStaffAdminAccess.CanOpen, "U3-17 closed while the host has not answered" );
	void Answer( DrnStaffAccess access ) => DrnStaffAdminLink.Waiting( new Reply { Ok = true, Access = access } );
	Answer( DrnStaffAccess.None );
	Check( !DrnStaffAdminAccess.CanOpen, "U3-17 closed for a player" );
	DrnStaffAdmin.Changed();
	Answer( new DrnStaffAccess( true, 50, "admin", ["spectate", "diagnostics"] ) );
	Check( DrnStaffAdminAccess.CanOpen, "U3-17 open once the host grants it" );
	DrnStaffAdmin.Changed();
	Answer( DrnStaffAccess.None );
	Check( !DrnStaffAdminAccess.CanOpen && DrnStaffCamera.Ended == 1 && DrnStaffOverlay.Stopped == 1, "U3-17 removal closes the tab, the staff camera and the overlay" );
	DrnStaffAdmin.Changed();
	Answer( new DrnStaffAccess( true, 50, "admin", [] ) );
	Connection.Local = new Connection();
	Check( !DrnStaffAdminAccess.CanOpen, "U3-17 a new connection starts closed" );

	// U3-27: the same checks for Q ("spawnmenu") and C ("inspectmenu").
	foreach ( var (key, mode, name) in new[] { ("spawnmenu", "SpawnMenu", "Q"), ("inspectmenu", "ContextMenuHost", "C") } )
	{
		GamePreferences.ToggleMenus = false;
		var hold = new MenuHost();
		Check( !hold.Frame() && hold.Frame( pressed: key ) && hold.Mode == mode && hold.Frame( held: key ) && !hold.Frame(), $"U3-27 {name} hold: open while held, shut on release" );
		GamePreferences.ToggleMenus = true;
		var toggle = new MenuHost();
		Check( toggle.Frame( pressed: key ) && toggle.Frame() && toggle.Frame() && !toggle.Frame( pressed: key ) && !toggle.Frame( held: key ) && !toggle.Frame(),
			$"U3-27 {name} toggle: stays after release, the next press shuts it" );
		GamePreferences.ToggleMenus = false;
		var pin = new MenuHost();
		pin.Frame( pressed: key );
		pin.TogglePin();
		Check( pin.Frame( held: key ) && pin.Frame() && pin.ToolsMenu.Pinned, $"U3-27 {name} pinned: stays after release" );
		pin.TogglePin();
		Check( !pin.Frame() && !pin.ToolsMenu.Pinned, $"U3-27 {name} unpinned: shuts" );
		var typing = new MenuHost();
		typing.Frame( pressed: key );
		typing.FocusText();
		Check( typing.Frame() && !(typing.Frame( pressed: key ) && typing.Frame()), $"U3-27 {name} typing pins it until the key is pressed again" );
	}
	Check( !Regex.IsMatch( router + Read( "Roleplay/Client/Interface/Spawn/DrnPickLayer.cs" ), @"ToggleMenus|TogglePin|stickOpen|""spawnmenu""|""inspectmenu""" ), "U3-27 the DarkRP Next router leaves open and pin to Sandbox's host" );
	Check( Regex.IsMatch( Read( "GameLoop/GamePreferences.Hud.cs" ), @"\[ConVar\( ""sandbox\.menu_toggle"", ConVarFlags\.Saved \)\][\s\S]{0,60}bool ToggleMenus" ), "U3-27 the hold or toggle choice is saved" );

	Console.WriteLine( $"U3 rows passed {checks} checks." );
} );
