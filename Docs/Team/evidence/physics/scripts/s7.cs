var scene = Game.ActiveScene;
var player = scene.GetAllComponents<Player>().First();
var log = new List<string>();
var shot = scene.Directory.FindByName( "drn_test_shot" ).First();
// 1. unghost: move the player clear of the crate
player.GameObject.WorldPosition = shot.WorldPosition + new Vector3( 0, 150, 0 );
await Task.Delay( 1000 );
var mr = shot.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );
log.Add( $"unghost after player left: ghost={DarkRPNext.DrnPhysicsSafety.IsGhosted(shot)} tintA={mr?.SceneObject?.ColorTint.a:0.00}" );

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
// 2. throw clamp
var a = await Spawn( player.WorldPosition + new Vector3( -300, 0, 120 ), "drn_test_throw" );
await Task.Delay( 300 );
var rb = a.Components.Get<Rigidbody>();
rb.Velocity = new Vector3( 0, -1500, 0 );
DamageBlame.Blame( a, player );
await Task.Delay( 100 );
log.Add( $"throw 1500 -> speed {rb.Velocity.Length:0} motion={rb.MotionEnabled}" );
var b = await Spawn( player.WorldPosition + new Vector3( -300, -200, 120 ), "drn_test_fling" );
await Task.Delay( 300 );
var rb2 = b.Components.Get<Rigidbody>();
rb2.Velocity = new Vector3( 0, -4000, 0 );
DamageBlame.Blame( b, player );
await Task.Delay( 100 );
log.Add( $"throw 4000 -> speed {rb2.Velocity.Length:0} motion={rb2.MotionEnabled}" );
// 3. damage
var c = await Spawn( player.WorldPosition + new Vector3( 200, 0, 40 ), "drn_test_hit" );
await Task.Delay( 300 );
var before = player.Health;
var d = new DamageInfo( 40, c, null );
d.Tags.Add( DamageTags.Impact );
player.OnDamage( d );
log.Add( $"impact 40 from moving-capable prop: health {before} -> {player.Health} motion={c.Components.Get<Rigidbody>().MotionEnabled} spawnProt={player.IsSpawnProtected} god={player.PlayerData?.IsGodMode}" );
before = player.Health;
var d2 = new DamageInfo( 10, c, null );
player.OnDamage( d2 );
log.Add( $"generic 10 from player-made prop: health {before} -> {player.Health}" );
before = player.Health;
var d3 = new DamageInfo( 5, null, null );
player.OnDamage( d3 );
log.Add( $"control generic 5 no attacker: health {before} -> {player.Health}" );
return log;
