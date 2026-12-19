var scene = Game.ActiveScene;
var player = scene.GetAllComponents<Player>().First();
var log = new List<string>();
async Task<GameObject> Spawn( Vector3 pos, string name )
{
	var sp = new PropSpawner( "models/citizen_props/crate01.vmdl" );
	await sp.Loading;
	var t = new Transform( pos, Rotation.Identity );
	var objs = await sp.Spawn( t, player );
	foreach ( var o in objs ) o.Name = name;
	scene.RunEvent<Global.ISpawnEvents>( x => x.OnPostSpawn( new Global.ISpawnEvents.PostSpawnData { Spawner = sp, Transform = t, Player = player.Network.Owner, Objects = objs } ) );
	return objs[0];
}
string State( GameObject g ) {
	var mr = g.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );
	return $"{g.Name}: ghost={DarkRPNext.DrnPhysicsSafety.IsGhosted(g)} tintA={mr?.SceneObject?.ColorTint.a:0.00} pos={g.WorldPosition} owner={g.Components.Get<Ownable>()?.Owner?.DisplayName}";
}
var inside = await Spawn( player.WorldPosition + Vector3.Up * 20, "drn_test_inside" );
log.Add( "same frame: " + State( inside ) );
var far = await Spawn( player.WorldPosition + player.WorldRotation.Forward * 300 + Vector3.Up * 30, "drn_test_far" );
log.Add( "same frame: " + State( far ) );
await Task.Delay( 1500 );
log.Add( "after 1.5s: " + State( inside ) );
log.Add( "after 1.5s: " + State( far ) );
log.Add( "player now " + player.WorldPosition );
return log;
