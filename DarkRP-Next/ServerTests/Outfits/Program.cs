using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	var root = typeof( Marker ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First( x => x.Key == "Root" ).Value;
	var checks = 0;
	var failed = new List<string>();
	void Check( bool pass, string label ) { if ( pass ) checks++; else failed.Add( label ); }

	var roles = new[] { "clerk", "dispatcher", "doctor", "greeter", "mechanic", "nurse", "paramedic", "police_officer", "resident", "taxi_driver", "teller" };
	var folder = Path.Combine( root, "Assets", "prefabs", "drn", "npc" );
	var found = Directory.GetFiles( folder, "outfit_*.prefab" ).Select( f => Path.GetFileNameWithoutExtension( f )["outfit_".Length..] ).OrderBy( x => x, StringComparer.Ordinal ).ToList();
	Check( found.SequenceEqual( roles ), "exactly the 11 role prefabs: " + string.Join( " ", found ) );

	var guids = new Dictionary<string, string>();
	foreach ( var role in roles.Where( found.Contains ) )
	{
		var file = JsonNode.Parse( File.ReadAllText( Path.Combine( folder, $"outfit_{role}.prefab" ) ) )["RootObject"];
		var objects = new List<JsonNode> { file };
		for ( var i = 0; i < objects.Count; i++ ) objects.AddRange( objects[i]["Children"]?.AsArray() ?? new JsonArray() );
		var components = objects.SelectMany( o => o["Components"]?.AsArray() ?? new JsonArray() ).ToList();
		JsonNode Component( string type ) => components.SingleOrDefault( c => (string)c["__type"] == type );
		bool Refers( JsonNode link, string type ) => link is not null && components.Any( c => (string)c["__guid"] == (string)link["component_id"] && ((string)c["__type"]).EndsWith( type ) )
			&& objects.Any( o => (string)o["__guid"] == (string)link["go"] );

		Check( (string)file["Name"] == $"drn_npc_{role}" && ((string)file["Tags"]).Split( ',' ).Contains( "drn_fixture" ), $"{role}: named for its role and tagged as a fixture" );
		Check( components.All( c => !((string)c["__type"]).Contains( "ScientistNpc" ) ), $"{role}: the Sandbox scientist behaviour is gone" );
		var npc = Component( "DarkRPNext.DrnBusinessNpc" );
		Check( (string)npc?["Role"] == role && Refers( npc["Renderer"], "SkinnedModelRenderer" ), $"{role}: one business NPC with its role and a renderer in this prefab" );

		var outfits = Component( "Sandbox.Npcs.NpcOutfits" );
		Check( outfits is not null && Refers( outfits["Dresser"], "Dresser" ), $"{role}: outfits wired to this prefab's dresser" );
		bool Cloth( JsonNode c ) => c is not null && Guid.TryParse( (string)c["Id"], out var id ) && id != Guid.Empty
			&& ((string)c["Path"]).StartsWith( "models/citizen_clothes/" ) && ((string)c["Path"]).EndsWith( ".clothing" );
		var sets = outfits?["Outfits"]?.AsArray() ?? new JsonArray();
		Check( sets.Count >= 2 && sets.All( s => ((string)s["Name"]).Length > 0 && s["Clothing"].AsArray().Count >= 2 && s["Clothing"].AsArray().All( Cloth ) ),
			$"{role}: at least two named outfits of base citizen clothing" );
		Check( sets.Select( s => string.Join( "+", s["Clothing"].AsArray().Select( c => (string)c["Path"] ).OrderBy( p => p ) ) ).Distinct().Count() == sets.Count, $"{role}: no outfit repeated" );
		var faces = outfits?["FacialAppearances"]?.AsArray() ?? new JsonArray();
		Check( faces.Count == 5 && faces.Select( f => (string)f["Name"] ).Distinct().Count() == 5 && faces.All( f => Cloth( f["Head"] )
			&& (f["Hair"] is null || Cloth( f["Hair"] )) && (f["Beard"] is null || Cloth( f["Beard"] )) && (double)f["HairTint"] is >= 0 and <= 1 ), $"{role}: five faces with a head and valid hair" );

		foreach ( var guid in objects.Concat( components ).Select( n => (string)n["__guid"] ) )
		{
			Check( guid is not null && !guids.ContainsKey( guid ), $"{role}: guid {guid} is also in {(guid is null ? "?" : guids.GetValueOrDefault( guid ))}" );
			if ( guid is not null ) guids[guid] = role;
		}
	}

	// Every prefab the game code names by path is one of the files above.
	var named = Directory.GetFiles( Path.Combine( root, "Code", "Roleplay" ), "*.cs", SearchOption.AllDirectories )
		.SelectMany( f => Regex.Matches( File.ReadAllText( f ), @"prefabs/drn/npc/outfit_([a-z_]+)\.prefab" ).Select( m => m.Groups[1].Value ) ).Distinct().ToList();
	Check( named.Count >= 5 && named.All( roles.Contains ), "prefab paths in the code exist: " + string.Join( " ", named ) );

	if ( failed.Count > 0 ) throw new Exception( $"{failed.Count} outfit check(s) failed ({checks} passed):\n" + string.Join( "\n", failed.Take( 30 ) ) );
	Console.WriteLine( $"Outfits passed {checks} checks (11 prefabs)" );
}

sealed class Marker;
