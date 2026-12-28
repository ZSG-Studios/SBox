// The Props list rules (user, 2026-12-23): nothing over 512 units, no vehicle parts in Steel.
using DarkRPNext;
using Sandbox;

var passed = 0;
var failed = 0;
void Check( bool ok, string name )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( $"FAIL {name}" ); }
}

// The models under each "Vehicle ..." heading of the Steel list as it shipped.
var vehicle = new List<string>();
var other = new List<string>();
var heading = "";
foreach ( var item in SteelList.Read( "original.spawn" ) )
{
	if ( item.Kind == SpawnlistItemKind.Title ) heading = item.Title;
	else (heading.StartsWith( "Vehicle" ) ? vehicle : other).Add( item.Ident["prop:".Length..] );
}
Check( vehicle.Count > 0 && other.Count > 0, "the shipped Steel list has vehicle parts and structural pieces to tell apart" );

// No vehicle parts.
var listed = vehicle.Where( path => DrnSpawnPolicy.Allows( "prop", path ) ).ToList();
Check( listed.Count == 0, $"no vehicle part can be spawned from Steel ({listed.Count} of {vehicle.Count} still can, e.g. {listed.FirstOrDefault()})" );
Check( vehicle.All( path => !DrnSpawnPolicy.Allows( $"prop:{path}" ) ), "nor by its saved ident" );
var lost = other.Where( path => !DrnSpawnPolicy.Allows( "prop", path ) ).ToList();
Check( lost.Count == 0, $"every other Steel piece stays ({lost.Count} gone, e.g. {lost.FirstOrDefault()})" );

// Nothing over 512 units on its longest side. Steel is exempt from the small-prop limit, not from this one.
var beam = other.First();
foreach ( var (path, set) in new[] { (beam, "Steel"), (ResourceLibrary.Decor, "decor") } )
{
	Check( !DrnSpawnPolicy.FitsProp( path, new Vector3( 513, 8, 8 ) ) && !DrnSpawnPolicy.FitsProp( path, new Vector3( 8, 513, 8 ) )
		&& !DrnSpawnPolicy.FitsProp( path, new Vector3( 8, 8, 513 ) ), $"a {set} model longer than 512 on any side is refused" );
}
Check( DrnSpawnPolicy.FitsProp( beam, new Vector3( 512, 8, 8 ) ), "a Steel piece of exactly 512 is allowed" );
Check( DrnSpawnPolicy.FitsProp( ResourceLibrary.Decor, new Vector3( 40, 40, 70 ) ), "an ordinary piece of furniture is allowed" );

// Building pieces are held to the same limit: Q lists none that is longer.
Check( DrnSpawnPolicy.AllowsBuilder( "1x1x1" ) && DrnSpawnPolicy.AllowsBuilder( "4x4x4" ), "building pieces up to 384 units are listed" );
Check( !DrnSpawnPolicy.AllowsBuilder( "8x8x8" ) && !DrnSpawnPolicy.AllowsBuilder( "plate1x8a" ), "a 768-unit cube or plate is not" );

Console.WriteLine( failed == 0 ? $"PropsList passed {passed} checks" : $"PropsList: {failed} failed, {passed} passed" );
return failed == 0 ? 0 : 1;
