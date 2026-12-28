// Server: a buggy with the garage driver chair, listed with the vehicles that were in the scene at startup, the way a map
// author's car is. The test map has none. The chair keeps the plain chair's settings. Returns the object id.
var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == long.Parse( "@OWNER@" ) );
var prefab = ResourceLibrary.Get<PrefabFile>( "vehicles/buggy/buggy.prefab" );
if ( player is null || prefab is null ) return "no player or prefab";
var go = GameObject.Clone( prefab, new CloneConfig
	{ Transform = new Transform( player.WorldPosition + Vector3.Left * 300f + Vector3.Up * 20f ), StartEnabled = false } );
go.Name = "drn_guest_car";
var car = go.GetComponentInChildren<FourWheelVehicle>( true );
var plain = car.Seat;
var chair = plain.GameObject.AddComponent<DarkRPNext.GarageDriverSeat>();
var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
foreach ( var p in typeof( BaseChair ).GetProperties( flags ) )
	if ( p.CanRead && p.SetMethod is { IsPublic: true } ) p.SetValue( chair, p.GetValue( plain ) );
car.Seat = chair;
plain.Destroy();
go.Enabled = true;
go.NetworkSpawn( true, null );
await Task.Delay( 1000 );
var type = AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => a.GetType( "DarkRPNext.GarageBindings" ) ).First( t => t is not null );
var any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
var registry = type.GetMethod( "Get", any | System.Reflection.BindingFlags.Static ).Invoke( null, new object[] { Game.ActiveScene } );
var authored = (System.Collections.IDictionary)type.GetField( "authored", any | System.Reflection.BindingFlags.Instance ).GetValue( registry );
authored[go.Id] = car;
return go.Id.ToString( "N" );
