using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// Players reach only DarkRP Next UI (CLAUDE.md, 2026-12-18). Offline, this fails when a game scene mounts an
/// inherited Sandbox UI component, when Code/Roleplay creates, opens or restores one (a component, a panel, a
/// popup, photo mode, a "classic" switch), or when the photo-mode block loses its calls.
/// The reachability audit behind it: Docs/QA/UI-Matrix.md and the QA note qa-reachable-sandbox-ui.md.
/// </summary>
internal static class SandboxUiChecks
{
	// Components DarkRP Next keeps on purpose: containers our own UI lives in, the notice source DrnNotices
	// restyles, and camera, post-process and map plumbing. Everything else that is not
	// DarkRPNext.* fails, so a newly mounted Sandbox panel is caught without naming it here.
	static readonly HashSet<string> AllowedSceneTypes =
	[
		"Sandbox.ScreenPanel", "Sandbox.HudLayer", "Sandbox.SpawnMenuHost", "Sandbox.UI.Notices",
		"Sandbox.CameraComponent", "Sandbox.Tonemapping", "DefaultTonemapping", "Sandbox.Bloom", "Sandbox.Vignette",
		"Sandbox.AmbientOcclusion", "Sandbox.Highlight", "Sandbox.ScreenSpaceReflections",
		"Sandbox.SceneInformation", "Sandbox.MapInstance",
	];

	// Inherited UI that DarkRP Next replaced. Creating or opening any of these from Code/Roleplay fails.
	const string InheritedUi = "Scoreboard|ScoreboardRow|Vitals|PickupFeed|PickupRow|Inventory|Feed|PressableHud|OwnerLabel"
		+ "|ToolInfoPanel|BuilderRadialMenu|CloudLoadRing|PhotoModeOverlay|ResourceSelectPopup|PipOverlay"
		+ "|MidPipPicker|PipFloatScrub|UISettingsPane|HudSettingsPage|SpawnMenu|ToolsMenu|ContextMenuHost|Nameplate";

	static readonly Regex CreatesInheritedUi = new(
		@"(?:\b(?:AddComponent|GetOrAddComponent|AddChild|Create|CreateChild|GetOrCreate)\s*<\s*(?:global::)?(?:Sandbox\.)?(?:UI\.)?(?<type>" + InheritedUi + @")\s*>"
		+ @"|\bnew\s+(?:global::)?(?:Sandbox\.)?(?:UI\.)?(?<type>" + InheritedUi + @")\s*[({]"
		+ @"|(?<![\w.])(?:global::)?(?:Sandbox\.)?(?:UI\.)?(?<type>" + InheritedUi + @")\.(?:Open|Show|Toggle|Create)\s*\("
		+ @"|(?<type>\bStartPhotoMode\b|spawnmenu_classic|menu_classic))",
		RegexOptions.ExplicitCapture );

	// Reachable today and owned elsewhere: (file under Code/Roleplay, inherited type). Each entry is printed
	// as a known gap; delete it when the owner removes the call, so the check then guards against it coming back.
	static readonly HashSet<(string File, string Type)> KnownReachable =
	[
		// Empty: UI Spawn replaced the Sandbox material picker (59bfe44).
	];

	internal static void Run( Action<bool,string> check )
	{
		var root = FindRoot();
		check( root != null, "no Sandbox UI: repository root with Code/Roleplay found" );
		if ( root == null ) return;

		// The scenes the game actually loads come from the project file; fall back to the known three in a scratch copy.
		var scenes = new[] { "scenes/drn_startup.scene", "scenes/minimal.scene", "scenes/drn_system.scene" };
		var project = Path.Combine( root, "darkrp_next.sbproj" );
		if ( File.Exists( project ) )
		{
			var meta = JsonNode.Parse( File.ReadAllText( project ) )?["Metadata"];
			var named = new[] { "MenuScene", "StartupScene", "SystemScene" }.Select( key => (string)meta?[key] ).ToArray();
			check( named.All( name => !string.IsNullOrEmpty( name ) ), "no Sandbox UI: project names its menu, startup and system scenes" );
			scenes = named.Where( name => !string.IsNullOrEmpty( name ) ).ToArray();
		}
		foreach ( var scene in scenes )
		{
			var path = Path.Combine( root, "Assets", scene );
			check( File.Exists( path ), $"no Sandbox UI: {scene} exists" );
			if ( !File.Exists( path ) ) continue;
			var types = Regex.Matches( File.ReadAllText( path ), "\"__type\"\\s*:\\s*\"([^\"]+)\"" ).Select( m => m.Groups[1].Value ).ToHashSet();
			var foreign = types.Where( type => !type.StartsWith( "DarkRPNext." ) && !AllowedSceneTypes.Contains( type ) ).Order().ToArray();
			check( foreign.Length == 0, $"no Sandbox UI: {scene} mounts only DarkRP Next and allowed components"
				+ (foreign.Length == 0 ? "" : " (found " + string.Join( ", ", foreign ) + ")") );
		}

		var roleplay = Path.Combine( root, "Code", "Roleplay" );
		var hits = new List<(string File, string Type, int Line)>();
		foreach ( var file in Directory.EnumerateFiles( roleplay, "*.*", SearchOption.AllDirectories )
			.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) ) )
		{
			var text = File.ReadAllText( file );
			var relative = Path.GetRelativePath( roleplay, file ).Replace( '\\', '/' );
			foreach ( Match match in CreatesInheritedUi.Matches( text ) )
				hits.Add( (relative, match.Groups["type"].Value, text[..match.Index].Count( c => c == '\n' ) + 1) );
		}
		var unknown = hits.Where( hit => !KnownReachable.Contains( (hit.File, hit.Type) ) ).ToArray();
		check( unknown.Length == 0, "no Sandbox UI: Code/Roleplay never creates, opens or restores inherited Sandbox UI"
			+ (unknown.Length == 0 ? "" : " (" + string.Join( "; ", unknown.Select( h => $"{h.File}:{h.Line} {h.Type}" ) ) + ")") );
		foreach ( var known in KnownReachable )
			Console.WriteLine( hits.Any( hit => (hit.File, hit.Type) == known )
				? $"KNOWN GAP (owner fixing): {known.File} opens Sandbox {known.Type}"
				: $"KNOWN GAP CLOSED: remove ({known.File}, {known.Type}) from SandboxUiChecks.KnownReachable" );

		// Photo mode is off in RP and no stock hint shows (Coordinator, 2026-12-18; HUD 98ca31c,
		// a783ac0): presses are cleared or undone before upstream reads them, by name only, so it compiles before and after the update. Upstream 54b4c49 removed
		// FreeCam, so HUD 0272112 dropped its block; there is no free camera to check.
		var block = Path.Combine( roleplay, "Client", "Interface", "HUD", "DrnPhotoModeBlock.cs" );
		var blockText = File.Exists( block ) ? File.ReadAllText( block ) : "";
		check( blockText.Contains( "GameObjectSystem<DrnPhotoModeBlock>" )
			&& blockText.Contains( "Listen( Stage.StartUpdate, int.MinValue, Block," )
			&& blockText.Contains( "internal const string Action = \"PhotoMode\";" ) && blockText.Contains( "Input.Clear( Action );" ),
			"no Sandbox UI: DrnPhotoModeBlock clears the PhotoMode press first each update" );
		check( Regex.IsMatch( blockText, "StockHints =\\s*\\{ \"openspawnmenu\", \"openinspectmenu\", \"openpausemenu\", Hint, \"editselection\" \\};" )
			&& blockText.Contains( "internal const string Hint = \"togglephotomode\";" )
			&& blockText.Contains( "foreach ( var name in StockHints ) hints.Cancel( name );" )
			&& blockText.Contains( "if ( Hints.ShowHints ) Hints.ShowHints = false;" ),
			"no Sandbox UI: every stock Sandbox hint is withdrawn and stock hints stay off" );

		// Audit fixes (2026-12-18), pinned so they can't come back. Each is code-only; the rendered result is on LocalRun-Checklist.
		string Read( string relative ) { var path = Path.Combine( roleplay, relative ); return File.Exists( path ) ? File.ReadAllText( path ) : ""; }
		var hide = Read( "Client/Interface/Spawn/DrnSpawnHide.scss" );
		var router = Read( "Client/Interface/Spawn/DrnSpawnRouter.cs" );
		check( Regex.IsMatch( hide, @"SpawnMenuHost SpawnMenu,\s*SpawnMenuHost \.pip-overlay,\s*ContextMenuHost \.tools-menu-slot,\s*ContextMenuHost \.settings-bar\s*\{\s*display: none;" )
			&& router.Contains( "HideSheet = \"/Roleplay/Client/Interface/Spawn/DrnSpawnHide.scss\";" ) && router.Contains( "hostPanel.StyleSheet.Load( HideSheet );" ),
			"no Sandbox UI: the stock Q menu, pips, C tools panel and C settings bar never draw (UI Spawn 59bfe44, e6c8335)" );
		var spawnDir = Path.Combine( roleplay, "Client", "Interface", "Spawn" );
		var spawnSources = Directory.Exists( spawnDir ) ? Directory.EnumerateFiles( spawnDir, "*.*", SearchOption.AllDirectories )
			.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) ).Select( File.ReadAllText ).ToArray() : [];
		check( spawnSources.Length > 0 && !spawnSources.Any( s => Regex.IsMatch( s, @"(?m)^(?!\s*//).*\bResourceSelectPopup\b" ) )
			&& !Regex.IsMatch( Read( "Client/Interface/Spawn/DrnSpawnTools.cs" ), @"(?m)^(?!\s*//).*\bSelectTool\b" ),
			"no Sandbox UI: the Q menu offers no Sandbox material picker and no Select tool" );
		var damage = Read( "Client/Interface/HUD/DrnHudMount.Damage.cs" );
		check( Regex.IsMatch( damage, @"var stock = pawn\.GetComponent<PlayerDamageIndicators>\(\);\s*if \(stock\.IsValid\(\) && stock\.Enabled\) stock\.Enabled = false;" )
			&& damage.Contains( "pawn.AddComponent<DrnDamageSource>()" ),
			"no Sandbox UI: Sandbox's damage arrows are switched off on the local pawn and DrnDamageCue has its own source (HUD 44192ac)" );
		var veto = Read( "Client/Interface/HUD/DrnHudVeto.cs" );
		check( veto.Contains( "class DrnHudVeto : Component, IHudEvents" )
			&& veto.Contains( "if ( !DrnNotices.Presenting ) hidden |= HudElement.Notices;" )
			&& veto.Contains( "if ( Scene.Get<DrnPlayerHud>() is not { Active: true } ) hidden |= HudElement.Crosshair;" )
			&& Regex.IsMatch( blockText, @"KeepVeto\(\);" ) && blockText.Contains( "holder.AddComponent<DrnHudVeto>()" ),
			"no Sandbox UI: stock notices and reticles hide whenever the DarkRP HUD isn't up, in every client scene (HUD d41522f)" );
		// CityNotices is only a forwarding stub now (HUD d202721): the window is gone, and every entry point opens City > Notices.
		var notices = Read( "Modules/Communication/Client/CityNotices.razor.cs" );
		var noticeFiles = Directory.EnumerateFiles( roleplay, "CityNotices*", SearchOption.AllDirectories ).Select( Path.GetFileName ).ToArray();
		var roleplaySources = Directory.EnumerateFiles( roleplay, "*.*", SearchOption.AllDirectories )
			.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) ).Select( File.ReadAllText ).ToArray();
		check( noticeFiles.SequenceEqual( ["CityNotices.razor.cs"] )
			&& Regex.IsMatch( notices, @"\[ConCmd\( ""rp_notices""[^\]]*\]\s*public static void Toggle\(\) => Open\(\s*(?:null\s*)?\);" )
			&& Regex.IsMatch( notices, @"internal static void Open\(\s*(?:DrnMenuShell\.Bookmark\? \w+\s*)?\) => DrnCityPage\.OpenNotices\(\);" )
			&& Regex.IsMatch( notices, @"internal static void OpenAttendance\(\s*(?:DrnMenuShell\.Bookmark \w+\s*)?\) => DrnCityPage\.OpenNotices\(\);" )
			&& Regex.Matches( notices, @"\{|=>" ).Count == 4
			&& !roleplaySources.Any( s => Regex.IsMatch( s, @"(?m)^(?!\s*//).*(AddComponent|GetOrAddComponent|Create)<CityNotices>" ) ),
			"no Sandbox UI: CityNotices is never mounted; rp_notices, Open and OpenAttendance only open City > Notices (HUD d202721; with or without the DrnMenuShell.Bookmark parameter HUD is dropping)" );
	}

	static string FindRoot()
	{
		for ( var dir = new DirectoryInfo( Directory.GetCurrentDirectory() ); dir != null; dir = dir.Parent )
			if ( Directory.Exists( Path.Combine( dir.FullName, "Code", "Roleplay" ) ) ) return dir.FullName;
		return null;
	}
}
