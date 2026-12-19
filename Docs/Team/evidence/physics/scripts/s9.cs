var scene = Game.ActiveScene;
var player = scene.GetAllComponents<Player>().First();
var log = new List<string>();
foreach ( var n in new[]{"drn_test_cam"} ) foreach ( var g in scene.Directory.FindByName( n ).ToList() ) g.Destroy();
// held near a player
var held = scene.Directory.FindByName( "drn_test_hit" ).First();
var rb = held.Components.Get<Rigidbody>();
held.WorldPosition = player.WorldPosition + new Vector3( 90, 0, 50 );
rb.Velocity = 0; rb.Gravity = false;
held.RunEvent<IPhysgunEvent>( x => x.OnPhysgunPickup() );
for ( int i = 0; i < 20; i++ ) { DamageBlame.Blame( held, player ); rb.Velocity = 0; await Task.Delay( 30 ); }
var mr = held.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );
log.Add( $"held 90u from player: ghost={DarkRPNext.DrnPhysicsSafety.IsGhosted(held)} tintA={mr?.SceneObject?.ColorTint.a:0.00}" );
var go = new GameObject( true, "drn_test_cam" );
var target = player.WorldPosition + new Vector3( 45, 0, 45 );
var eye = player.WorldPosition + new Vector3( 120, -200, 100 );
go.WorldPosition = eye; go.WorldRotation = Rotation.LookAt( target - eye );
var cam = go.AddComponent<CameraComponent>(); cam.IsMainCamera = false; cam.Priority = -100; cam.FieldOfView = 60;
log.Add( "cam=" + go.Id );
return log;
