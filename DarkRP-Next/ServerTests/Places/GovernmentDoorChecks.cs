using System.Globalization;
using System.Text.RegularExpressions;
using DarkRPNext;

// R-02: no City Hall or courthouse door is ever for sale. The rule (DowntownGovernment) runs over every opening position
// written in the Downtown sources, so a door added inside either building fails here until it is listed.
static class GovernmentDoors
{
	internal static void Run( Action<bool, string> check, string root )
	{
		var folder = Path.Combine( root, "Code/Roleplay/Modules/Downtown" );
		var row = new Regex( @"""downtown\.((?:door|single|pair|roller|double|slide)\w*)""\s*,\s*(?:new(?: Vector3)?\(\s*)?(-?[\d.]+)f?\s*,\s*(-?[\d.]+)f?" );
		var inside = new SortedSet<string>( StringComparer.Ordinal );
		var all = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var file in Directory.GetFiles( folder, "Downtown*.cs" ) )
			foreach ( Match m in row.Matches( File.ReadAllText( file ) ) )
			{
				var id = "downtown." + m.Groups[1].Value;
				var x = float.Parse( m.Groups[2].Value, CultureInfo.InvariantCulture );
				var y = float.Parse( m.Groups[3].Value, CultureInfo.InvariantCulture );
				all.Add( id );
				if ( DowntownGovernment.Footprints.Any( f => x >= f.MinX && x <= f.MaxX && y >= f.MinY && y <= f.MaxY ) )
					inside.Add( id );
			}
		check( all.Count > 200, $"government doors: the opening sources are read ({all.Count} ids)" );
		check( inside.Count >= 20, $"government doors: the two buildings hold their doors ({inside.Count})" );
		var forSale = inside.Where( id => !DowntownGovernment.Owns( id ) ).ToArray();
		check( forSale.Length == 0, "government doors: every door inside City Hall or the courthouse is listed: " + string.Join( ", ", forSale ) );
		check( DowntownGovernment.Owns( "downtown.pair017_left" ) && DowntownGovernment.Owns( "downtown.pair017_right" )
			&& !DowntownGovernment.Owns( "downtown.door086" ) && !DowntownGovernment.Owns( "downtown.pair015" ) && !DowntownGovernment.Owns( null ),
			"government doors: both leaves of a double door count; shop doors do not" );

		var buildings = File.ReadAllText( Path.Combine( folder, "DowntownBuildings.cs" ) );
		check( buildings.Contains( "|| DowntownGovernment.Owns( row.Id ) ) )" ), "government doors: the sale catalog skips them" );
		var named = Regex.Matches( buildings, @"Building\( ""downtown\.bldg_\w+""[^;]*?\)," ).SelectMany( m => Regex.Matches( m.Value, @"""downtown\.(?:door|pair|single|roller)\w*""" ) )
			.Select( m => m.Value.Trim( '"' ) ).ToArray();
		check( named.Length > 10 && named.All( id => !DowntownGovernment.Owns( id ) ), "government doors: no named building for sale holds one" );
	}
}
