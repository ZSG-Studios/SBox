// Server: job spawn markers for the owner's current job under the launch map, beside the ordinary spawn points (the test
// map has none). Returns "x:y;x:y;..." of the markers. REMOVE true takes them away again.
foreach ( var old in Game.ActiveScene.GetAllObjects( true ).Where( g => g.Name == "drn_test_jobspawns" ).ToArray() ) old.Destroy();
if ( bool.Parse( "@REMOVE@" ) ) return "removed";
var owner = Connection.All.FirstOrDefault( c => c.SteamId.Value == long.Parse( "@OWNER@" ) );
// Read by reflection: the API is server-only, and the offline check compiles the steps against the client assembly.
var lookup = AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => a.GetType( "DarkRPNext.Api.Rp+Jobs" )?.GetMethod( "TryGetCurrent" ) ).FirstOrDefault( m => m is not null );
var asked = new object[] { owner, null };
if ( owner is null || lookup is null || !(bool)lookup.Invoke( null, asked ) ) return "no player or job";
var job = (string)asked[1];
var map = Game.ActiveScene.GetAllComponents<MapInstance>().FirstOrDefault( m => m.Active && m.UseMapFromLaunch && m.IsLoaded );
if ( map is null ) return "no launch map";
var spawns = Game.ActiveScene.GetAllComponents<SpawnPoint>().Select( s => s.WorldPosition ).ToArray();
var root = new GameObject( map.GameObject, true, "drn_test_jobspawns" );
var placed = new System.Collections.Generic.List<string>();
foreach ( var spawn in spawns )
foreach ( var offset in new[] { new Vector3( 120, 120, 0 ), new Vector3( -120, 120, 0 ), new Vector3( 120, -120, 0 ), new Vector3( -120, -120, 0 ) } )
{
	var at = spawn + offset;
	// Far enough from every ordinary spawn point that the ordinary spawn cannot pass for a job spawn.
	if ( placed.Count >= 16 || spawns.Any( s => (s - at).WithZ( 0 ).Length < 60 ) ) continue;
	var point = new GameObject( root, true, "job spawn " + placed.Count );
	point.WorldPosition = at;
	var marker = point.AddComponent<DarkRPNext.JobSpawnMarker>();
	marker.JobId = job;
	marker.PointId = "drn.test_" + placed.Count;
	placed.Add( ((int)at.x) + ":" + ((int)at.y) );
}
return string.Join( ";", placed );
