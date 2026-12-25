// U3-34, U3-35: prop safety acts only on a scene ROOT that has a Rigidbody and an Ownable (or was just spawned).
// Map lifts and buttons are children of the MapInstance. These pin the DarkRP side that keeps them out of reach.
using System.Reflection;
using System.Text.RegularExpressions;

static class MapMachineryChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var root = typeof( MapMachineryChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First( a => a.Key == "DrnRoot" ).Value;
		var code = Path.Combine( root, "Code", "Roleplay" );

		var locks = File.ReadAllText( Path.Combine( code, "Modules", "BuildAccess", "Server", "DrnCityLocks.Server.cs" ) );
		check( locks.Contains( "foreach ( var root in Scene.Children.ToArray() )" ) && !locks.Contains( "Scene.GetAllObjects" ),
			"U3-35: the city lock walks scene roots and, for the map's object, its direct pieces; never every object in the scene" );

		var adds = Directory.GetFiles( code, "*.cs", SearchOption.AllDirectories )
			.Where( f => Regex.IsMatch( File.ReadAllText( f ), @"(AddComponent|GetOrAddComponent|Components\.(Create|GetOrCreate))<Rigidbody>" ) )
			.Select( Path.GetFileName ).ToArray();
		check( adds.SequenceEqual( new[] { "DrnObjectCard.Wiring.Dev.cs" } ),
			"U3-35: no DarkRP code puts a Rigidbody on a lift, door or button (only the dev wiring box): " + string.Join( ", ", adds ) );

		// The scenes darkrp_next.sbproj starts. The other scene files are Sandbox's own test maps.
		var moving = new[] { "drn_startup", "drn_system", "minimal" }
			.Where( s => File.ReadAllText( Path.Combine( root, "Assets", "scenes", s + ".scene" ) ).Contains( "Sandbox.Rigidbody" ) ).ToArray();
		check( moving.Length == 0, "U3-34, U3-35: no scene the game starts places a physics object of its own: " + string.Join( ", ", moving ) );

	}
}
