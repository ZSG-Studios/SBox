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
	var root = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
	// Run from a HEAD export (or a mutant copy), the checks read that tree, not the shared working tree.
	if ( File.Exists( Path.Combine( Environment.CurrentDirectory, "Code/Roleplay/Modules/PhysicsSafety/Shared/DrnPhysicsSafety.cs" ) ) )
		root = Environment.CurrentDirectory;
	var src = new Sources( root );
	Rules.Run( Check );
	OptIn.Run( Check, src, root );
	Skips.Run( Check, src );
	Damage.Run( Check, src );
	GrabTag.Run( Check, src );
	VehiclePass.Run( Check, src );
	DevGate.Run( Check, src );
	Console.WriteLine( $"PhysicsSafety passed {checks} checks" );
}

/// <summary>Reads Code/Roleplay sources with line comments stripped and finds member bodies by brace matching.</summary>
sealed class Sources( string root )
{
	public string Root { get; } = root;

	public string Read( string relative ) =>
		Regex.Replace( File.ReadAllText( Path.Combine( Root, relative ) ).Replace( "\r\n", "\n" ), @"(?m)(?<!:)//.*$", "" );

	public string Module( string file ) => Read( $"Code/Roleplay/Modules/PhysicsSafety/Shared/{file}" );

	/// <summary>The body of the member whose declaration starts with <paramref name="signature"/>: from it to its closing brace, or an expression body to ';'.</summary>
	public static string Body( string text, string signature )
	{
		var at = text.IndexOf( signature, StringComparison.Ordinal );
		if ( at < 0 ) return "";
		var open = text.IndexOf( '{', at );
		var arrow = text.IndexOf( "=>", at, StringComparison.Ordinal );
		if ( arrow >= 0 && (open < 0 || arrow < open) ) return text[at..(text.IndexOf( ';', arrow ) + 1)];
		var depth = 0;
		for ( var i = open; i < text.Length; i++ )
		{
			if ( text[i] == '{' ) depth++;
			else if ( text[i] == '}' && --depth == 0 ) return text[at..(i + 1)];
		}
		return "";
	}

	public static bool InOrder( string body, params string[] steps )
	{
		var at = 0;
		foreach ( var step in steps )
		{
			var i = body.IndexOf( step, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + step.Length;
		}
		return true;
	}

	public static string Const( string text, string name ) =>
		Regex.Match( text, $@"const\s+string\s+{name}\s*=\s*""(?<v>[^""]*)""" ) is { Success: true } m ? m.Groups["v"].Value : null;
}

// The record compiled as it is: ProtectFixtures is on by default and FixturesOn needs both switches.
static class Rules
{
	internal static void Run( Action<bool, string> check )
	{
		var on = typeof( DrnPhysicsSafetyRules ).GetProperty( "FixturesOn", BindingFlags.Instance | BindingFlags.NonPublic );
		check( on is not null, "DrnPhysicsSafetyRules.FixturesOn exists" );
		bool FixturesOn( DrnPhysicsSafetyRules r ) => (bool)on.GetValue( r );
		var d = DrnPhysicsSafetyRules.Defaults;
		check( d.ProtectFixtures && d.Enabled && FixturesOn( d ), "fixture protection is on by default" );
		check( !FixturesOn( d with { ProtectFixtures = false } ), "ProtectFixtures false turns fixture protection off" );
		check( !FixturesOn( d with { Enabled = false } ), "the master switch Enabled false turns fixture protection off" );
		check( FixturesOn( d with { AntiPush = false, Ghosting = false, Guards = false } ), "fixture protection does not hang on AntiPush, Ghosting or Guards" );
	}
}

// 1–3. Every way a city NPC, counter or shelf comes into the world carries drn_fixture.
static class OptIn
{
	const string Tag = "drn_fixture";

	static bool PrefabTagged( string root, string prefab )
	{
		var path = Path.Combine( root, "Assets", prefab );
		if ( !File.Exists( path ) ) return false;
		var tags = Regex.Match( File.ReadAllText( path ), @"""Tags""\s*:\s*""(?<t>[^""]*)""" ).Groups["t"].Value;
		return tags.Split( ',' ).Select( t => t.Trim() ).Contains( Tag );
	}

	internal static void Run( Action<bool, string> check, Sources src, string root )
	{
		check( Sources.Const( src.Module( "DrnPhysicsSafety.Fixtures.cs" ), "FixtureTag" ) == Tag, "DrnPhysicsSafety.FixtureTag is \"drn_fixture\"" );

		// 1. Every outfit prefab.
		var outfits = Directory.EnumerateFiles( Path.Combine( root, "Assets/prefabs/drn/npc" ), "outfit_*.prefab" ).ToList();
		var untagged = outfits.Where( f => !PrefabTagged( root, Path.GetRelativePath( Path.Combine( root, "Assets" ), f ).Replace( '\\', '/' ) ) )
			.Select( Path.GetFileName ).ToList();
		check( outfits.Count >= 8 && untagged.Count == 0, $"every NPC outfit prefab ({outfits.Count}) has drn_fixture in its root Tags: missing on " + string.Join( ", ", untagged ) );

		// 2. DrnBusinessNpc tags itself.
		var npc = src.Read( "Code/Roleplay/Modules/Npcs/Shared/DrnBusinessNpc.cs" );
		check( Sources.Const( npc, "FixtureTag" ) == Tag, "DrnBusinessNpc.FixtureTag is \"drn_fixture\"" );
		check( Sources.Body( npc, "protected override void OnStart()" ).Contains( "GameObject.Tags.Add( FixtureTag );" ), "DrnBusinessNpc adds the fixture tag in OnStart" );

		// 3. Stores, Medical and Services spawn paths.
		var stores = src.Read( "Code/Roleplay/Modules/Stores/Server/GameManager.Stores.Server.cs" );
		check( Sources.Const( stores, "StoreFixtureTag" ) == Tag, "Stores' StoreFixtureTag is \"drn_fixture\"" );
		check( Regex.Matches( stores, @"\.Tags\.Add\(\s*StoreFixtureTag\s*\)" ).Count >= 3, "Stores tags its counter, clerk and shelves with StoreFixtureTag" );
		var clerk = Sources.Const( src.Read( "Code/Roleplay/Modules/Stores/Server/StoreSites.Server.cs" ), "DefaultClerkPrefab" );
		check( clerk is not null && PrefabTagged( root, clerk ), $"Stores' default clerk prefab {clerk} carries drn_fixture" );

		var medical = Sources.Body( src.Read( "Code/Roleplay/Modules/Medical/Shared/GameManager.Medical.Flow.cs" ), "private GameObject MedicalSpawnNpc(" );
		check( medical.Contains( "go.Tags.Add( DrnBusinessNpc.FixtureTag );" ), "Medical's NPC spawn adds DrnBusinessNpc.FixtureTag" );

		var services = src.Read( "Code/Roleplay/Modules/Services/Server/GameManager.Services.Server.cs" );
		var npcPrefab = Sources.Body( services, "private static string NpcPrefab(" );
		var paths = Regex.Matches( npcPrefab, @"""(?<p>[^""]+\.prefab)""" ).Select( m => m.Groups["p"].Value ).ToList();
		check( paths.Count >= 3 && paths.All( p => PrefabTagged( root, p ) ), "every Services NPC prefab carries drn_fixture: " + string.Join( ", ", paths.Where( p => !PrefabTagged( root, p ) ) ) );
		check( Sources.Body( services, "private GameObject SpawnServiceNpc(" ).Contains( "GameObject.Clone( prefab," ), "Services spawns its NPCs from NpcPrefab's prefab (so the prefab's tag comes along)" );

		// Services 6cd5107: the static fallback van is scenery (a fixture); the drivable van is a vehicle, never a fixture
		// (moving cars pass through fixtures), so it only refuses the physgun.
		var van = Sources.Body( services, "private GameObject SpawnServiceVan(" );
		check( Sources.InOrder( van, "collider.Static = true;", "go.Tags.Add( DrnPhysicsSafety.FixtureTag );", "go.Tags.Add( \"physgun_disabled\" );" )
			&& Regex.Matches( van, @"Tags\.Add\(\s*(?:DrnPhysicsSafety\.FixtureTag|""drn_fixture"")\s*\)" ).Count == 1,
			"the static fallback service van is a fixture; the drivable van is not, and refuses the physgun instead" );
	}
}

// 4. Fixtures and city-locked roots are never adopted as player props; city roots are never player-made.
static class Skips
{
	internal static void Run( Action<bool, string> check, Sources src )
	{
		var system = src.Module( "DrnPhysicsSafety.cs" );
		var adopt = Sources.Body( system, "private DrnPropSafety Adopt( GameObject root )" );
		check( Sources.InOrder( adopt, "if ( root.Tags.Has( FixtureTag ) ) return null;", "if ( IsCityRoot( root ) )", "return null;", "root.Components.Create<DrnPropSafety>()" ),
			"Adopt returns null for a fixture and for a city-locked root before it creates DrnPropSafety" );
		var city = Sources.Body( system, "internal static bool IsCityRoot( GameObject root )" );
		check( city.Contains( "DrnCityLock" ) && city.Contains( ".Locked" ) && !city.Contains( "Connection.Host" ) && !city.Contains( "IsCity(" ),
			"IsCityRoot reads the host-only DrnCityLock marker and Locked, never owner == host (editor and listen hosts are players)" );
		var damage = src.Module( "DrnPhysicsSafety.Damage.cs" );
		check( Sources.Body( damage, "private static bool IsPlayerMade(" ).Contains( "!IsCityRoot( root )" ), "IsPlayerMade excludes city-locked roots" );
		var fixtures = src.Module( "DrnPhysicsSafety.Fixtures.cs" );
		check( Sources.Body( fixtures, "public static bool Protect( GameObject go )" ).Contains( "root.Components.Get<DrnPropSafety>()?.Destroy();" )
			&& Sources.Body( fixtures, "private void FixtureTick(" ).Contains( "root.Components.Get<DrnPropSafety>()?.Destroy();" ),
			"Protect and the fixture scan drop prop tracking from a root that becomes a fixture" );
	}
}

// 5. Damage to a fixture is cancelled first, before the player-only path.
static class Damage
{
	internal static void Run( Action<bool, string> check, Sources src )
	{
		var damaging = Sources.Body( src.Module( "DrnPhysicsSafety.Damage.cs" ), "void Component.IDamageable.IEvents.OnDamaging(" );
		check( Sources.InOrder( damaging, "if ( current.FixturesOn && e.Victim.Root.Tags.Has( FixtureTag )", "e.Cancelled = true;", "e.AcceptedDamage = 0;", "return;",
				"e.Victim.Components.Get<Player>() is not { } victim" ),
			"OnDamaging cancels every hit on a fixture (FixturesOn) before the player-only path" );
		check( damaging.IndexOf( "!Networking.IsHost", StringComparison.Ordinal ) is >= 0 and var host && host < damaging.IndexOf( "FixtureTag", StringComparison.Ordinal ),
			"the fixture damage decision runs on the host only" );
	}
}

// 6. physgun_disabled: added to fixtures, removed only where this module added it.
static class GrabTag
{
	internal static void Run( Action<bool, string> check, Sources src )
	{
		var module = Directory.EnumerateFiles( Path.Combine( src.Root, "Code/Roleplay/Modules/PhysicsSafety" ), "*.cs", SearchOption.AllDirectories )
			.Select( f => (File: Path.GetFileName( f ), Text: src.Read( Path.GetRelativePath( src.Root, f ) )) ).ToList();
		var fixtures = module.Single( x => x.File == "DrnPhysicsSafety.Fixtures.cs" ).Text;
		check( Sources.Const( fixtures, "NoPhysgunTag" ) == "physgun_disabled", "the grab refusal uses Sandbox's own physgun_disabled tag" );
		var apply = Sources.Body( fixtures, "private void ApplyFixture(" );
		check( Sources.InOrder( apply, "go.Tags.Add( NoPhysgunTag );", "noGrabTagged.Add( go );" ), "every physgun_disabled it adds is remembered" );
		var removes = module.Sum( x => Regex.Matches( x.Text, @"Tags\.Remove\(\s*(?:NoPhysgunTag|""physgun_disabled"")\s*\)" ).Count );
		check( removes == 1 && apply.Contains( "else if ( !on && noGrabTagged.Remove( go ) ) go.Tags.Remove( NoPhysgunTag );" ),
			"physgun_disabled is removed in one place only, and only from objects this module tagged" );
	}
}

// Vehicles pass through fixtures only: never through players.
static class VehiclePass
{
	internal static void Run( Action<bool, string> check, Sources src )
	{
		var fixtures = src.Module( "DrnPhysicsSafety.Fixtures.cs" );
		check( Sources.Const( fixtures, "VehicleGhostTag" ) == "drn_fixture_pass", "the vehicle pass tag is drn_fixture_pass" );
		var system = src.Module( "DrnPhysicsSafety.cs" );
		check( system.Contains( "next.Pairs[new CollisionRules.Pair( FixtureTag, VehicleGhostTag )] = CollisionRules.Result.Ignore;" )
			&& system.Contains( "world.GetCollisionRule( FixtureTag, VehicleGhostTag ) != CollisionRules.Result.Ignore" ),
			"drn_fixture x drn_fixture_pass = Ignore, and the rule is re-added when missing" );
		var pairs = Regex.Matches( system, @"CollisionRules\.Pair\((?<a>[^)]*)\)" ).Select( m => m.Groups["a"].Value ).Where( a => a.Contains( "VehicleGhostTag" ) ).ToList();
		check( pairs.Count == 1 && pairs[0].Contains( "FixtureTag" ), "drn_fixture_pass pairs with nothing but drn_fixture (a passing car still hits players)" );
		check( Sources.Body( fixtures, "private void VehicleFixtureTick(" ).Contains( "if ( !current.FixturesOn ||" ), "vehicle passing is released when fixture protection is off" );
	}
}

// 7. rp_dev_physics only exists outside SERVER builds and only acts in the editor dev session.
static class DevGate
{
	internal static void Run( Action<bool, string> check, Sources src )
	{
		var dev = src.Module( "DrnPhysicsSafety.Dev.cs" );
		var cmd = dev.IndexOf( "[ConCmd( \"rp_dev_physics\"", StringComparison.Ordinal );
		var ifNot = dev.IndexOf( "#if !SERVER", StringComparison.Ordinal );
		var endif = dev.LastIndexOf( "#endif", StringComparison.Ordinal );
		check( cmd > 0 && ifNot >= 0 && ifNot < cmd && endif > cmd && !dev[..ifNot].Contains( "ConCmd" ) && !dev[endif..].Contains( "ConCmd" ),
			"rp_dev_physics sits inside #if !SERVER" );
		var body = Sources.Body( dev, "internal static void DevCommand(" );
		check( Sources.InOrder( body, "if ( !DrnDevSession.Active", "return;", "Player.FindLocalPlayer()" ), "rp_dev_physics returns unless DrnDevSession.Active, before it touches the world" );
	}
}
