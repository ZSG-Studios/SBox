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
	if ( File.Exists( Path.Combine( Environment.CurrentDirectory, "Code/Roleplay/Modules/WorldPickups/Shared/DrnWorldPickups.cs" ) ) )
		root = Environment.CurrentDirectory;
	var src = new Sources( root );
	Rules.Run( Check );
	var drop = src.Module( "DrnWorldPickups.cs" );
	Check( drop.Contains( "new CollisionRules.Pair( tag, PickupTag )] = CollisionRules.Result.Trigger" ) &&
		drop.Contains( "new CollisionRules.Pair( PickupTag, PickupTag )] = CollisionRules.Result.Ignore" ), "pickup contacts preserved" );
	Check( !drop.Contains( "GhostOpacity" ) && !drop.Contains( "CollisionRules.Pair( tag, GhostTag" ) && !drop.Contains( "ISpawnEvents" ), "no prop adoption, ghost look or collision listener" );
	OptIn.Run( Check, src, root );
	Console.WriteLine( $"PhysicsSafety passed {checks} checks" );
}

/// <summary>Reads Code/Roleplay sources with line comments stripped and finds member bodies by brace matching.</summary>
sealed class Sources( string root )
{
	public string Root { get; } = root;

	public string Read( string relative ) =>
		Regex.Replace( File.ReadAllText( Path.Combine( Root, relative ) ).Replace( "\r\n", "\n" ), @"(?m)(?<!:)//.*$", "" );

	public string Module( string file ) => Read( $"Code/Roleplay/Modules/WorldPickups/Shared/{file}" );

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

// World drop lifecycle settings remain independent of prop protection.
static class Rules
{
	internal static void Run( Action<bool, string> check )
	{
		var rules = WorldPickupRules.Defaults;
		check( rules.PickupsOn && !(rules with { Enabled = false }).PickupsOn, "pickup master switch" );
		check( !(rules with { Pickups = false }).PickupsOn, "pickup switch" );
		check( typeof(WorldPickupRules).GetProperties().All( p => p.Name is "Defaults" or "Enabled" || p.Name.Contains("Pickup") ), "no prop controls in pickup settings" );
	}
}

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
		check( Sources.Const( src.Module( "DrnWorldPickups.cs" ), "FixtureTag" ) == Tag, "DrnWorldPickups.FixtureTag is \"drn_fixture\"" );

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
		var posts = src.Read( "Code/Roleplay/Modules/Npcs/Shared/GameManager.Npcs.cs" );
		check( posts.Contains( "private const string BusinessNpcFixtureTag = DrnBusinessNpc.FixtureTag;" ),
			"the NPC placement alias uses DrnBusinessNpc.FixtureTag" );
		check( Sources.InOrder( medical, "var go = GameObject.Clone( prefab,", "StartEnabled = false", "if ( !go.IsValid() ) return null;",
			"go.Tags.Add( BusinessNpcFixtureTag );", "go.Flags |= GameObjectFlags.NotSaved;", "SetBusinessNpcFacing( go, yaw );", "return go;" ),
			"Medical tags the valid disabled NPC before setting its flags and facing and returning it" );

		var services = src.Read( "Code/Roleplay/Modules/Services/Server/GameManager.Services.Server.cs" );
		var npcPrefab = Sources.Body( services, "private static string NpcPrefab(" );
		var paths = Regex.Matches( npcPrefab, @"""(?<p>[^""]+\.prefab)""" ).Select( m => m.Groups["p"].Value ).ToList();
		check( paths.Count >= 3 && paths.All( p => PrefabTagged( root, p ) ), "every Services NPC prefab carries drn_fixture: " + string.Join( ", ", paths.Where( p => !PrefabTagged( root, p ) ) ) );
		check( Sources.Body( services, "private GameObject SpawnServiceNpc(" ).Contains( "GameObject.Clone( prefab," ), "Services spawns its NPCs from NpcPrefab's prefab (so the prefab's tag comes along)" );

		// A parked job car is a vehicle, never a fixture (moving cars pass through fixtures), so it only refuses the physgun.
		var car = Sources.Body( src.Read( "Code/Roleplay/Modules/Vehicles/Shared/GameManager.JobCars.cs" ), "private static GameObject SpawnJobCar(" );
		check( Sources.InOrder( car, "go.Tags.Add( \"physgun_disabled\" );", "c.GameObject.Tags.Add( \"physgun_disabled\" );", "go.NetworkSpawn();" )
			&& !car.Contains( "FixtureTag" ) && !car.Contains( "drn_fixture" ), "job cars are not fixtures and refuse the physgun" );
	}
}
