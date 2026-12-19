using System.Text.Json;
using System.Text.RegularExpressions;

// Release Audit: the Downtown door markers (Modules/Downtown/DowntownBuildings.cs, one Building( group, title, entrance,
// doors... ) call per group) and the property groups in Assets/darkrp/property/downtown/*.drnprop (GroupId, DoorKeys) must
// list the same groups and the same keys. A door id maps to its key with DowntownBuildings.DoorKey ('.' -> '-').
static class DowntownKeyChecks
{
	internal static void Run( Action<bool, string> check )
	{
		// Property.csproj copies both inputs next to the build, so the check never depends on the working directory.
		var copied = Path.Combine( AppContext.BaseDirectory, "downtown" );
		var assetFolder = Path.Combine( copied, "assets" );
		check( File.Exists( Path.Combine( copied, "DowntownBuildings.cs" ) ) && Directory.Exists( assetFolder ),
			"DowntownBuildings.cs and the downtown .drnprop files are copied into the build" );
		if ( !Directory.Exists( assetFolder ) ) return;

		var source = File.ReadAllText( Path.Combine( copied, "DowntownBuildings.cs" ) );
		var markers = new Dictionary<string, string[]>( StringComparer.Ordinal );
		foreach ( Match call in Regex.Matches( source, @"\bBuilding\(\s*((?:""[^""]*""\s*,?\s*)+)\)" ) )
		{
			var args = Regex.Matches( call.Groups[1].Value, @"""([^""]*)""" ).Select( m => m.Groups[1].Value ).ToArray();
			if ( args.Length < 4 ) continue; // the factory's own signature has no string literals
			check( markers.TryAdd( args[0], args[3..].Select( door => door.Replace( '.', '-' ) ).Order( StringComparer.Ordinal ).ToArray() ),
				"each downtown group is defined once in DowntownBuildings.cs: " + args[0] );
		}

		var assets = new Dictionary<string, string[]>( StringComparer.Ordinal );
		foreach ( var file in Directory.EnumerateFiles( assetFolder, "*.drnprop" ) )
		{
			using var json = JsonDocument.Parse( File.ReadAllText( file ) );
			var group = json.RootElement.GetProperty( "GroupId" ).GetString() ?? "";
			var keys = json.RootElement.GetProperty( "DoorKeys" ).EnumerateArray().Select( key => key.GetString() ?? "" )
				.Order( StringComparer.Ordinal ).ToArray();
			check( group == "downtown." + Path.GetFileNameWithoutExtension( file ) && assets.TryAdd( group, keys ),
				"each downtown .drnprop is named after its own group: " + Path.GetFileName( file ) );
		}

		check( markers.Count == 7 && assets.Count == 7 && markers.Keys.Order().SequenceEqual( assets.Keys.Order() ),
			$"DowntownBuildings.cs and the .drnprop files list the same 7 groups (code {markers.Count}, assets {assets.Count})" );
		foreach ( var (group, doors) in markers )
			check( assets.TryGetValue( group, out var keys ) && keys.SequenceEqual( doors ),
				$"{group}: door markers [{string.Join( ", ", doors )}] match the .drnprop keys [{string.Join( ", ", keys ?? [] )}]" );
		check( markers.Values.Sum( doors => doors.Length ) == 18 && assets.Values.Sum( keys => keys.Length ) == 18,
			"18 downtown door keys on each side" );
	}
}
