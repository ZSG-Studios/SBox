using System.Text.RegularExpressions;

var root = Directory.GetCurrentDirectory();
while ( root is not null && !Directory.Exists( Path.Combine( root, "Assets", "models", "drn" ) ) ) root = Path.GetDirectoryName( root );
if ( root is null ) { Console.WriteLine( "FAIL run from inside the project" ); return 1; }
var assets = Path.Combine( root, "Assets" );
var engine = Environment.GetEnvironmentVariable( "DRN_ENGINE" )
	?? Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.UserProfile ), "Documents/Codex/2026-12-21/gr/outputs/sbox/game" );
var engineAssets = Directory.Exists( Path.Combine( engine, "addons" ) )
	? Directory.GetDirectories( Path.Combine( engine, "addons" ) ).Select( d => Path.Combine( d, "Assets" ) ).Where( Directory.Exists ).ToArray() : [];

var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }
bool Has( string dir, string path ) => File.Exists( Path.Combine( dir, path ) ) || File.Exists( Path.Combine( dir, path + "_c" ) );
bool Resolves( string path ) => Has( assets, path ) || engineAssets.Any( d => Has( d, path ) );
List<string> Refs( string file ) => Regex.Matches( File.ReadAllText( file ), "\"([A-Za-z0-9_ ./-]+\\.(?:obj|fbx|vmat|vmdl|clothing|prefab|png))\"" )
	.Select( x => x.Groups[1].Value ).Distinct().ToList();
void Asset( string path, string what )
{
	var file = Path.Combine( assets, path );
	if ( !File.Exists( file ) || !File.Exists( file + "_c" ) ) { Check( false, $"{what}: {path} and its compiled file" ); return; }
	var missing = Refs( file ).Where( r => !Resolves( r ) ).ToList();
	// A model's mesh and material, one level down.
	foreach ( var r in Refs( file ).Where( r => r.EndsWith( ".vmdl" ) || r.EndsWith( ".vmat" ) ).Where( r => File.Exists( Path.Combine( assets, r ) ) ) )
		missing.AddRange( Refs( Path.Combine( assets, r ) ).Where( x => !Resolves( x ) ) );
	Check( missing.Count == 0, $"{what}: {path}, compiled, with all it points at{(missing.Count == 0 ? "" : " (missing " + string.Join( ", ", missing ) + ")")}" );
}

Check( engineAssets.Length > 0, "the engine's assets are there to resolve citizen clothing (DRN_ENGINE)" );
foreach ( var (model, what) in new[] { ("counter", "counter"), ("shelf", "shelf"), ("sign", "signage"), ("lot_sign", "car lot sign"), ("lot_bollard", "car lot bollard") } )
	Asset( $"models/drn/store/{model}.vmdl", what );
// Every built-in car has its prefab. Bodies that come from cloud packages are not in this folder, so only our own files are followed.
var carList = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/Vehicles/Shared/OwnedVehicleModels.cs" ) );
var cars = Regex.Matches( carList, "\"(prefabs/drn/vehicles/[a-z_]+\\.prefab)\"" ).Select( x => x.Groups[1].Value ).Distinct().ToList();
Check( cars.Count == 9, $"nine built-in cars besides the buggy ({cars.Count})" );
foreach ( var car in cars )
{
	var file = Path.Combine( assets, car );
	if ( !File.Exists( file ) || !File.Exists( file + "_c" ) ) { Check( false, $"car: {car} and its compiled file" ); continue; }
	var lost = Refs( file ).Where( r => r.StartsWith( "models/drn/" ) && !Resolves( r ) ).ToList();
	Check( lost.Count == 0, $"car: {car}, compiled, with our models it points at{(lost.Count == 0 ? "" : " (missing " + string.Join( ", ", lost ) + ")")}" );
}

// Every outfit a business type names has its prefab.
var policy = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Configuration/BusinessPolicy.Server.cs" ) );
var named = Regex.Matches( policy, "Store\\( \"[^\"]+\", \"[^\"]+\", \"([a-z_]+)\"" ).Select( x => x.Groups[1].Value )
	.Concat( Regex.Matches( policy, "DrnBusinessGroup\\.\\w+, (?:true|false), (?:true|false), \"([a-z_]+)\"" ).Select( x => x.Groups[1].Value ) ).Distinct().ToList();
var outfits = Directory.GetFiles( Path.Combine( assets, "prefabs/drn/npc" ), "outfit_*.prefab" ).Select( f => Path.GetFileNameWithoutExtension( f )[7..] ).Order().ToList();
Check( named.Count >= 5 && named.All( outfits.Contains ), $"every outfit a business type names exists ({string.Join( ", ", named )})" );
Check( outfits.Count == 11, $"eleven outfits ({string.Join( ", ", outfits )})" );
foreach ( var role in outfits ) Asset( $"prefabs/drn/npc/outfit_{role}.prefab", $"outfit {role}" );

Console.WriteLine( failures == 0 ? "StoreAssets passed" : $"StoreAssets: {failures} failed" );
return failures == 0 ? 0 : 1;
