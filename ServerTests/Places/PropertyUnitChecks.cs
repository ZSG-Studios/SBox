using System;
using System.Linq;
using DarkRPNext;

static class PropertyUnits
{
	public static void Run( Action<bool, string> check )
	{
		var units = DowntownUnits.All.Select( u => (u.Title, Roots: u.Roots.Split( ' ' )) ).ToArray();
		var roots = units.SelectMany( u => u.Roots ).ToArray();
		check( units.Length is > 80 and < 130 && roots.Length > 190, "property units: doors are grouped, not sold one by one" );
		check( roots.Distinct().Count() == roots.Length, "property units: a door is in one unit" );
		check( units.Select( u => u.Title ).Distinct().Count() == units.Length
			&& units.All( u => u.Title.Length <= 80 && !u.Title.StartsWith( "Downtown " ) && !u.Title.Contains( "door" ) ),
			"property units: every unit has its own readable name" );
		check( roots.All( id => !DowntownGovernment.Owns( "downtown." + id ) && !id.StartsWith( "manhole" ) ),
			"property units: no government door or hatch is in a unit" );
		check( new[] { "door086", "pair008", "pair015", "door020", "singlesite161" }.All( shop => units.Single( u => u.Roots.Contains( shop ) ).Roots.Length == 1 ),
			"property units: each built-in shop front keeps its own title" );
	}
}
