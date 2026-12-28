// Server: a stove beside A, since no map places a processing station yet. Used by 74-processing. Returns the object id.
var pawn = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == long.Parse( "@OWNER@" ) );
var station = System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => a.GetType( "DarkRPNext.DrnProcessingStation" ) ).FirstOrDefault( t => t is not null );
if ( pawn is null || station is null ) return "no player or station type";
foreach ( var old in Game.ActiveScene.Children.Where( x => x.Name == "drn_mp_stove" ).ToList() ) old.Destroy();
var go = new GameObject( true, "drn_mp_stove" );
go.WorldPosition = pawn.WorldPosition + Vector3.Left * 60f;
var component = go.Components.Create( Game.TypeLibrary.GetType( station ) );
station.GetProperty( "Kind" ).SetValue( component, "stove" );
go.AddComponent<ModelRenderer>().Model = Model.Load( "models/dev/box.vmdl" );
go.LocalScale = new Vector3( 0.8f, 0.8f, 0.8f );
go.NetworkSpawn( true, null );
return go.Id.ToString();
