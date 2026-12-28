// The city's job cars (ambulance, police car, company cars) carry the root tag prop safety skips ("city"). The shared city lock must not add
// it: a player's prop the lock reached before its owner was known would then escape prop safety for good.
static class CityVehicleChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var root = typeof( CityVehicleChecks ).Assembly.GetCustomAttributes( typeof( System.Reflection.AssemblyMetadataAttribute ), false )
			.Cast<System.Reflection.AssemblyMetadataAttribute>().First( a => a.Key == "DrnRoot" ).Value;
		string Read( string file ) => File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules", file ) ).ReplaceLineEndings( "\n" );
		bool TaggedBeforeSpawn( string source, string after )
		{
			var at = source.IndexOf( after, StringComparison.Ordinal );
			var tag = at < 0 ? -1 : source.IndexOf( "go.Tags.Add( \"city\" );", at, StringComparison.Ordinal );
			return tag >= 0 && source.IndexOf( "go.NetworkSpawn();", at, StringComparison.Ordinal ) > tag;
		}
		check( TaggedBeforeSpawn( Read( "Vehicles/Shared/GameManager.JobCars.cs" ), "go.Name = bay.Name;" ),
			"city vehicles: every job car is tagged before it spawns" );
		var locks = Read( "BuildAccess/Server/DrnCityLocks.Server.cs" );
		check( !locks.Contains( "Tags.Add( \"city\"" ) && System.Text.RegularExpressions.Regex.Matches( locks, "Tags\\.Add\\(" ).Count == 1,
			"city vehicles: the city lock adds only its own tag, which prop safety does not skip" );
		var safeguard = Path.Combine( root, "Assets/safeguard/Server/SafeguardBodies.server.csx" );
		// The Safeguard copy is local and not in Git, so this rule is checked only where it exists.
		check( !File.Exists( safeguard ) || File.ReadAllText( safeguard ).Contains( "root.Tags.Has( \"city\" )" ), "city vehicles: Safeguard skips \"city\" roots" );
	}
}
