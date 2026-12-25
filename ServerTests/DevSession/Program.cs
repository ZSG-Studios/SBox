using System.Reflection;
using System.Text.RegularExpressions;
using DarkRPNext;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	ActiveChecks.Run( Check );
	BoundaryChecks.Run( Check );
	DevProcessingChecks.Run( Check );
	ConCmdChecks.Run( Check );
	Console.WriteLine( $"DevSession passed {checks} checks" );
}

// DrnDevSession.Active in the client build: true only with the switch on, in the editor, not dedicated, on the host.
static class ActiveChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var focusHas = typeof( DrnDevSession ).Assembly.GetType( "DarkRPNext.DrnFocus" )?.GetProperty( "Has", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static );
		foreach ( var enabled in new[] { false, true } )
		foreach ( var editor in new[] { false, true } )
		foreach ( var dedicated in new[] { false, true } )
		foreach ( var host in new[] { false, true } )
		{
			DrnDevSession.Enabled = enabled;
			Application.IsEditor = editor;
			Application.IsDedicatedServer = dedicated;
			Networking.IsHost = host;
			var expected = enabled && editor && !dedicated && host;
			check( DrnDevSession.Active == expected,
				$"Active is {expected} with switch={enabled} editor={editor} dedicated={dedicated} host={host}" );
			// DrnFocus.Has (Server): the window's focus, or the dev session for unfocused editor checks (CLAUDE.md 0609c4a).
			// Found by reflection until it lands, so this suite builds before and after.
			if ( focusHas != null )
				foreach ( var focused in new[] { false, true } )
				{
					Application.IsFocused = focused;
					check( (bool)focusHas.GetValue( null ) == (focused || expected),
						$"DrnFocus.Has is {focused || expected} with focused={focused} switch={enabled} editor={editor} dedicated={dedicated} host={host}" );
				}
		}
		DrnDevSession.Enabled = false;
		Application.IsFocused = false;
		if ( focusHas == null ) Console.WriteLine( "DrnFocus not on main yet: its focus checks are skipped" );
	}
}

// Source boundaries over Code/: the dedicated server build (SERVER) contains no dev session code at all.
static class BoundaryChecks
{
	static readonly Regex DevName = new( @"\bDev[A-Z]\w*" );

	internal static void Run( Action<bool, string> check )
	{
		var code = typeof( BoundaryChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.Single( a => a.Key == "DrnCode" ).Value;
		check( Directory.Exists( Path.Combine( code, "Roleplay" ) ), "the Code folder is found: " + code );
		var files = Directory.EnumerateFiles( code, "*.*", SearchOption.AllDirectories )
			.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) )
			.Where( f => !f.Contains( $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}" )
				&& !f.Contains( $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}" ) )
			.ToList();
		string Rel( string f ) => Path.GetRelativePath( code, f ).Replace( '\\', '/' );

		// The switch itself: the SERVER build has Active as the constant false.
		var session = File.ReadAllText( Path.Combine( code, "Roleplay/Core/Shared/DrnDevSession.cs" ) );
		check( Regex.IsMatch( session, @"#if SERVER\s*(///[^\n]*\n\s*)*public static bool Active => false;\s*#else" ),
			"DrnDevSession.Active is the constant false in the SERVER build" );
		// With Active constant false under SERVER, DrnFocus.Has is exactly the window's focus on a dedicated build.
		if ( session.Contains( "DrnFocus" ) )
			check( Regex.IsMatch( session, @"\bHas => Application\.IsFocused \|\| DrnDevSession\.Active;" )
				&& !Regex.IsMatch( session, @"#if[^\n]*\n(?:(?!#endif)[\s\S])*\bHas =>" ),
				"DrnFocus.Has is Application.IsFocused || DrnDevSession.Active, outside any #if, so SERVER builds read focus only" );

		// 1. No server file mentions the dev session.
		var serverHits = files.Where( f => f.EndsWith( ".Server.cs" ) )
			.SelectMany( f => Lines( f ).Where( l => l.Code.Contains( "DrnDevSession" ) || DevName.IsMatch( l.Code ) )
				.Select( l => $"{Rel( f )}:{l.Number}" ) ).ToList();
		check( serverHits.Count == 0, "no *.Server.cs file references the dev session: " + string.Join( ", ", serverHits ) );

		// 2. Every Dev* name (hook declarations, calls, handlers) outside .Server.cs is in client-only code.
		var exposed = new List<string>();
		var hookFiles = 0;
		foreach ( var file in files.Where( f => !f.EndsWith( ".Server.cs" ) ) )
		{
			var hits = Lines( file ).Where( l => DevName.IsMatch( l.Code ) ).ToList();
			if ( hits.Count > 0 ) hookFiles++;
			exposed.AddRange( hits.Where( l => !l.ClientOnly ).Select( l => $"{Rel( file )}:{l.Number}" ) );
		}
		check( hookFiles >= 5 && exposed.Count == 0,
			$"every Dev* hook and handler sits under #if !SERVER ({hookFiles} files): " + string.Join( ", ", exposed ) );

		// 3. Calls that pass the RPC caller into a dev handler only happen in client-only code (covered by 2),
		// and each handler that takes the caller refuses anyone but the editor's own connection first.
		var devFiles = files.Where( f => Path.GetFileName( f ).StartsWith( "GameManager.DevSession" ) ).ToList();
		check( devFiles.Count >= 1, "dev session handler files found" );
		var unguarded = new List<string>();
		var handlers = 0;
		var marketHandlers = 0;
		foreach ( var file in devFiles )
		{
			var lines = File.ReadAllLines( file );
			for ( var i = 0; i < lines.Length; i++ )
			{
				if ( !Regex.IsMatch( lines[i], @"^\s*(private|internal|public)?\s*void Dev\w+\(\s*Connection caller\b" ) ) continue;
				handlers++;
				var body = string.Join( " ", lines.Skip( i + 1 ).SkipWhile( l => l.Trim() == "{" ).Take( 1 ) );
				var viaMarket = Regex.IsMatch( body, @"^\s*if \( DevMarketSession\( caller, (token|code) \) is not \{ \} dev \) return;\s*$" );
				marketHandlers += viaMarket ? 1 : 0;
				if ( !viaMarket && !body.Contains( "DevSessionFor( caller )" ) ) unguarded.Add( $"{Rel( file )}:{i + 1}" );
			}
		}
		check( handlers >= 5 && unguarded.Count == 0,
			$"each of the {handlers} caller handlers starts with DevSessionFor( caller ): " + string.Join( ", ", unguarded ) );

		// Property quote and confirm share one gate. It must itself refuse on DevSessionFor before touching any state.
		var market = File.ReadAllText( devFiles.Single( f => Path.GetFileName( f ) == "GameManager.DevSession.Property.cs" ) );
		check( marketHandlers == 2 && Regex.IsMatch( market,
				@"private DevProfile DevMarketSession\( Connection caller, Guid request \)\s*\{\s*if \( request == Guid\.Empty \|\| DevSessionFor\( caller \) is not \{ \} dev \|\|[^;&]*\) return null;" ),
			"the property market gate refuses first unless DevSessionFor( caller ) admits the caller" );

		// 4. DevSessionFor refuses unless the session is active, the caller is the local connection and the
		// scene is not the editor scene.
		var main = File.ReadAllText( devFiles.Single( f => Path.GetFileName( f ) == "GameManager.DevSession.cs" ) );
		var gate = main.Split( "private DevProfile DevSessionFor( Connection caller )" ) is { Length: 2 } parts
			? parts[1].Split( "return null;" )[0] : "";
		check( gate.Contains( "!DrnDevSession.Active" ) && gate.Contains( "ReferenceEquals( caller ?? Connection.Local, Connection.Local )" )
			&& gate.Contains( "Scene.IsEditor" ), "DevSessionFor requires Active, the local connection and a play scene" );

		// 5. Starting loadout in the editor (Server fdf0f3a, user decision 2026-12-18): the dev profile seeds no weapon items,
		// and the client-only OnPlayerLoadout gives exactly the physics gun and tool gun, only while the dev session is active.
		var seed = main.Split( "devProfile = new DevProfile();" ) is { Length: 2 } seedParts ? seedParts[1].Split( "devProfile.Inventory[id] = count;" )[0] : "";
		check( seed.Contains( "(\"goods.apple\"," ) && !seed.Contains( "dev.pistol" ) && !seed.Contains( "dev.crowbar" )
			&& !System.Text.RegularExpressions.Regex.IsMatch( seed, "camera|colt|crowbar|pistol|smg|shotgun|rifle", System.Text.RegularExpressions.RegexOptions.IgnoreCase ),
			"the dev profile seeds no weapon items (dev.pistol and dev.crowbar stay buyable only)" );
		// b2dff90: the non-dedicated OnPlayerLoadout lives in DrnLoadoutGuard (client-only block); the editor rule in
		// GameManager.DevSession.Loadout.cs is the built-in pair plus owned dev weapons only while the dev session runs.
		var loadoutFile = devFiles.SingleOrDefault( f => Path.GetFileName( f ) == "GameManager.DevSession.Loadout.cs" );
		var loadoutLines = loadoutFile is null ? new List<Line>() : Lines( loadoutFile ).Where( l => l.Code.Trim().Length > 0 ).ToList();
		check( loadoutLines.Count > 0 && loadoutLines.All( l => l.ClientOnly ), "GameManager.DevSession.Loadout.cs is wholly #if !SERVER" );
		var loadout = loadoutFile is null ? "" : File.ReadAllText( loadoutFile ).ReplaceLineEndings( "\n" );
		var ruleBody = loadout.Split( "internal static DrnLoadoutGuard.Rule LoadoutRuleFor( Connection owner )" ) is { Length: 2 } rp ? rp[1].Split( "\n\t}" )[0] : "";
		check( ruleBody.Contains( "var rule = DrnLoadoutGuard.BuiltInRule();" )
			&& ruleBody.Contains( "if ( DrnDevSession.Active && Current is { devProfile: { } dev } manager )" )
			&& ruleBody.Contains( "manager.DevOwned( dev, item.Id ) > 0 ) rule.Allowed.Add(" ) && !ruleBody.Contains( "Start" ),
			"the editor rule is the built-in pair, allowing owned dev weapons only while the dev session is active, never adding to Start" );
		var guardFile = files.SingleOrDefault( f => Path.GetFileName( f ) == "DrnLoadoutGuard.cs" );
		var guard = guardFile is null ? "" : File.ReadAllText( guardFile ).ReplaceLineEndings( "\n" );
		check( guard.Contains( "BuiltIn = { \"weapons/physgun/physgun.prefab\", \"weapons/toolgun/toolgun.prefab\" };" ),
			"the built-in starting list is exactly physgun + toolgun" );
		var guardLines = guardFile is null ? new List<Line>() : Lines( guardFile );
		var hook = guardLines.Where( l => l.Code.Contains( "OnPlayerLoadout( PlayerLoadoutEvent e )" ) ).ToList();
		var onLoadout = guard.Split( "void Global.IPlayerEvents.OnPlayerLoadout( PlayerLoadoutEvent e )" ) is { Length: 2 } lp ? lp[1].Split( "\n\t}" )[0] : "";
		check( hook.Count == 1 && hook[0].ClientOnly && onLoadout.Contains( "if ( !Networking.IsHost || e is null || e.Cancelled ) return;" )
			&& onLoadout.Contains( "var rule = GameManager.LoadoutRuleFor( owner );" ) && onLoadout.Contains( "e.Items = rule.Start.Select(" )
			&& onLoadout.Split( "e.Items" ).Length == 2, "the non-dedicated OnPlayerLoadout is client-only, host-only, and sets Items once from the rule's Start" );
		check( guard.Contains( "\"weapons/crowbar/crowbar.prefab\", \"weapons/usp/usp.prefab\", \"weapons/physgun/physgun.prefab\"" )
			&& guard.Contains( "\"weapons/toolgun/toolgun.prefab\", \"weapons/camera/camera.prefab\"" ),
			"SandboxDefaults lists crowbar, usp, physgun, toolgun and camera" );
		var enforce = guard.Split( "internal static void Enforce( Player player, HashSet<string> remembered )" ) is { Length: 2 } ep ? ep[1] : "";
		// Server efebcf8: a job loadout's Revoke keys are removed too unless Allowed; NeverRemoved tools stay; StripAll empties the bag.
		var neverAt = enforce.IndexOf( "if ( NeverRemoved.Contains( key ) ) continue;", StringComparison.Ordinal );
		var stripAt = enforce.IndexOf( "if ( rule.StripAll ) { bag.Remove( weapon ); continue; }", StringComparison.Ordinal );
		var ruleAt = enforce.IndexOf( "if ( rule.Allowed.Contains( key ) || !(defaults.Contains( key ) || remembered.Contains( key ) || rule.Revoke?.Contains( key ) == true) ) continue;", StringComparison.Ordinal );
		check( neverAt > 0 && stripAt > neverAt && ruleAt > stripAt, "Enforce keeps NeverRemoved tools before StripAll, and removes a Revoke key unless the rule allows it" );
		check( ruleAt > 0
			&& enforce.IndexOf( "bag.Remove( weapon );" ) is > 0 and var rm && enforce.IndexOf( "bag.Pickup( path, false );" ) > rm
			&& enforce.Contains( "if ( !held.Contains( Key( path ) ) )" ) && guard.Contains( "_ = EnforceAfterRestore( player, remembered );" ),
			"after every spawn Enforce removes Sandbox-default or remembered weapons the rule doesn't allow, then gives back missing Start items" );
	}

	internal record struct Line( int Number, string Code, bool ClientOnly );

	// Lines with // comments removed, and whether each is compiled only without SERVER.
	internal static IEnumerable<Line> Lines( string file )
	{
		var stack = new List<(string Condition, bool Else)>();
		var number = 0;
		foreach ( var raw in File.ReadLines( file ) )
		{
			number++;
			var trimmed = raw.Trim();
			if ( trimmed.StartsWith( "#if " ) ) { stack.Add( (Normalize( trimmed[4..] ), false) ); continue; }
			if ( trimmed.StartsWith( "#elif " ) && stack.Count > 0 ) { stack[^1] = (Normalize( trimmed[6..] ), false); continue; }
			if ( trimmed.StartsWith( "#else" ) && stack.Count > 0 ) { stack[^1] = (stack[^1].Condition, true); continue; }
			if ( trimmed.StartsWith( "#endif" ) && stack.Count > 0 ) { stack.RemoveAt( stack.Count - 1 ); continue; }
			var comment = raw.IndexOf( "//", StringComparison.Ordinal );
			var codeText = comment >= 0 ? raw[..comment] : raw;
			if ( codeText.TrimStart().StartsWith( "@*" ) || codeText.TrimStart().StartsWith( "*" ) ) codeText = "";
			yield return new Line( number, codeText, stack.Any( f => ClientOnly( f.Condition, f.Else ) ) );
		}
	}

	static string Normalize( string condition ) => Regex.Replace( condition.Split( "//" )[0], @"\s+", " " ).Trim();

	// "!SERVER" (or "!SERVER && X") in its if-branch, or "SERVER" in its else-branch.
	static bool ClientOnly( string condition, bool inElse ) =>
		inElse ? condition == "SERVER" : condition == "!SERVER" || condition.StartsWith( "!SERVER &&" ) || condition.EndsWith( "&& !SERVER" );
}

// Processing in the editor dev session (Server v2 df33bd9d): rp_dev_station and the stand-in follow the host's rules.
static class DevProcessingChecks
{
	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var next = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( next < 0 ) return false;
			at = next + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		var code = typeof( DevProcessingChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnCode" ).Value;
		string Read( string relative ) { var path = Path.Combine( code, relative ); return File.Exists( path ) ? File.ReadAllText( path ).ReplaceLineEndings( "\n" ) : ""; }
		var dev = Read( "Roleplay/Core/Shared/GameManager.DevSession.Processing.cs" );
		var main = Read( "Roleplay/Core/Shared/GameManager.DevSession.cs" );

		check( dev.StartsWith( "#if !SERVER\n", StringComparison.Ordinal ) && dev.TrimEnd().EndsWith( "#endif", StringComparison.Ordinal ),
			"dev processing: the whole stand-in is left out of the SERVER build" );
		check( InOrder( dev, "[ConCmd( \"rp_dev_station\"", "private void DevStation()", "if ( DevSessionFor( Connection.Local ) is null || !pawn.IsValid() )",
				"return;", "go.AddComponent<DrnProcessingStation>().Kind = \"workbench\";" ),
			"dev processing: rp_dev_station places a workbench only while the dev session is active" );
		check( InOrder( main, "internal void DevSessionTick()", "if ( DevSessionFor( Connection.Local ) is not { } dev ) return;", "DevProcessTick( dev );" ),
			"dev processing: DevSessionTick advances the dev process only while the dev session is active" );
		check( InOrder( main, "dev.PushedPawn = pawn.GameObject.Id;", "DevBankPush( dev );", "DevApplyArmor( dev, pawn );" )
			&& InOrder( Read( "Roleplay/Modules/Banking/Shared/GameManager.Banking.Dev.cs" ), "private void DevBankPush( DevProfile dev )", "ReceiveBankBalances(", "DevPushJob( dev," ),
			"dev session: each new pawn gets cash and bank balances, then the job" );
		check( dev.Contains( "new( \"dev.apple_juice\", \"workbench\"" ) && dev.Contains( "new( \"dev.bread_basket\", \"workbench\"" )
			&& InOrder( dev, "new( \"dev.field_kit\", \"workbench\"", "[\"dev.medic\"] )" ),
			"dev processing: three dev recipes: affordable, MissingInputs and job-locked (WrongJob)" );
		// Same rules as the host (ProcessReach 150, ProcessLeash 250, free units only, one at a time).
		check( InOrder( dev, "partial void DevProcessStart(", "if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;",
				"if ( devProcess is not null ) { Refuse( DrnProcessRefusal.Busy ); return; }",
				"!(pawn.WorldPosition.Distance( station.WorldPosition ) <= 150f) ) { Refuse( DrnProcessRefusal.WrongStation ); return; }",
				"if ( recipe.Jobs is { Count: > 0 } jobs && !jobs.Contains( dev.JobId ) ) { Refuse( DrnProcessRefusal.WrongJob ); return; }",
				"DevOwned( dev, input.Product ) - dev.Equipped.Values.Count( x => x == input.Product ) < input.Quantity" ),
			"dev processing: one at a time, the station within 150, job-locked recipes refused, free units only" );
		check( InOrder( dev, "private void DevProcessTick( DevProfile dev )",
				"!(pawn.WorldPosition.Distance( job.Station.WorldPosition ) <= 250f) )", "DevProcessSettle( dev, false, DrnProcessRefusal.Interrupted );",
				"else if ( Time.NowDouble >= job.Due )", "DevProcessSettle( dev, true, DrnProcessRefusal.None );" ),
			"dev processing: dying, the station gone or beyond 250 refunds; due finishes" );
	}
}
