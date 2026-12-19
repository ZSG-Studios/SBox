var scene = Game.ActiveScene;
var player = scene.GetAllComponents<Player>().First();
var sp = new PropSpawner( "models/citizen_props/crate01.vmdl" );
await sp.Loading;
var made = new List<GameObject>();
var origin = player.WorldPosition + new Vector3( -200, 300, 20 );
for ( int i = 0; i < 45; i++ )
{
	var t = new Transform( origin + new Vector3( (i % 9) * 45, (i / 9) * 45, 0 ), Rotation.Identity );
	var objs = await sp.Spawn( t, player );
	foreach ( var o in objs ) o.Name = "drn_test_cap";
	scene.RunEvent<Global.ISpawnEvents>( x => x.OnPostSpawn( new Global.ISpawnEvents.PostSpawnData { Spawner = sp, Transform = t, Player = player.Network.Owner, Objects = objs } ) );
	made.AddRange( objs );
}
await Task.Delay( 1500 );
var all = scene.GetAllComponents<Ownable>().Where( o => o.GameObject.IsRoot && o.Owner == player.Network.Owner && o.GameObject.Components.Get<Rigidbody>() is not null ).Select( o => o.GameObject ).ToList();
var unfrozen = all.Count( g => g.Components.Get<Rigidbody>().MotionEnabled );
var frozenNew = made.Select( (g, i) => (g, i) ).Where( x => !x.g.Components.Get<Rigidbody>().MotionEnabled ).Select( x => x.i ).ToList();
return $"owned props {all.Count}, unfrozen {unfrozen}; frozen among the 45 new (index): {string.Join(",", frozenNew)}";
