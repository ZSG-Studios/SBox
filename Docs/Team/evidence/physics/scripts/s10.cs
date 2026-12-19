var scene = Game.ActiveScene;
var player = scene.GetAllComponents<Player>().First();
var log = new List<string>();
var held = scene.Directory.FindByName( "drn_test_hit" ).First();
var rb = held.Components.Get<Rigidbody>();
held.RunEvent<IPhysgunEvent>( x => x.OnPhysgunDrop() );
rb.Gravity = true;
held.WorldPosition = player.WorldPosition + new Vector3( 400, 0, 50 );
await Task.Delay( 1000 );
log.Add( $"dropped and away: ghost={DarkRPNext.DrnPhysicsSafety.IsGhosted(held)}" );
// lag guard: wake the cap crates, then stall 6 frames at 220 ms
var caps = scene.Directory.FindByName( "drn_test_cap" ).ToList();
foreach ( var c in caps ) { var b = c.Components.Get<Rigidbody>(); if ( b.MotionEnabled ) b.Velocity = Vector3.Up * 150; }
await Task.Delay( 50 );
var awakeBefore = caps.Count( c => { var b = c.Components.Get<Rigidbody>(); return b.MotionEnabled && !b.Sleeping; } );
for ( int i = 0; i < 7; i++ ) { System.Threading.Thread.Sleep( 220 ); await Task.Delay( 1 ); }
await Task.Delay( 200 );
var motion = caps.Count( c => c.Components.Get<Rigidbody>().MotionEnabled );
log.Add( $"lag: awake before {awakeBefore}, unfrozen cap crates after stall {motion} of {caps.Count}" );
return log;
