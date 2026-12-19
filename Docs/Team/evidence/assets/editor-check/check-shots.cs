// Assets v2 editor check, part 2: rendered shots in a scratch scene (sun + fill + ambient, grey background).
// Writes PNGs to OUT and returns a log. Same API use as Docs/Team/evidence/assets/icon-render/render-weapon-icons.cs.
var OUT = @"C:\Users\ZacharyR\Documents\S&Box\darkrp_next\Docs\Team\evidence\assets\editor-check";
System.IO.Directory.CreateDirectory( OUT );
var log = new System.Text.StringBuilder();

void SetMaterial( ModelRenderer r, string path )
{
	var m = Material.Load( path );
	var prop = r.GetType().GetProperty( "MaterialOverride" );
	if ( prop is not null ) prop.SetValue( r, m ); else r.SetMaterialOverride( m, null );
}
GameObject Prop( string model, Vector3 at, float yaw = 0, float scale = 1, string material = null )
{
	var go = new GameObject( true, model );
	go.WorldPosition = at; go.WorldRotation = Rotation.FromYaw( yaw ); go.WorldScale = scale;
	var r = go.Components.Create<ModelRenderer>();
	r.Model = Model.Load( model );
	if ( material is not null ) SetMaterial( r, material );
	return go;
}
void Lights()
{
	var sun = new GameObject( true, "sun" ).Components.Create<DirectionalLight>();
	sun.WorldRotation = Rotation.From( 50, 150, 0 ); sun.LightColor = Color.White * 2.4f; sun.Shadows = true;
	var fill = new GameObject( true, "fill" ).Components.Create<DirectionalLight>();
	fill.WorldRotation = Rotation.From( 25, -40, 0 ); fill.LightColor = new Color( 0.55f, 0.6f, 0.7f ); fill.Shadows = false;
	var amb = new GameObject( true, "amb" ).Components.Create<AmbientLight>();
	amb.Color = new Color( 0.45f, 0.47f, 0.52f );
}
void Shot( string name, Vector3 eye, Vector3 target, float fov = 50 )
{
	var camGo = new GameObject( true, "cam" );
	var cam = camGo.Components.Create<CameraComponent>();
	camGo.WorldPosition = eye; camGo.WorldRotation = Rotation.LookAt( (target - eye).Normal );
	cam.FieldOfView = fov; cam.ZNear = 2; cam.ZFar = 6000;
	cam.BackgroundColor = new Color( 0.62f, 0.68f, 0.76f );
	cam.ClearFlags = ClearFlags.Color | ClearFlags.Depth | ClearFlags.Stencil;
	var bmp = new Bitmap( 1920, 1080 );
	cam.RenderToBitmap( bmp );
	System.IO.File.WriteAllBytes( System.IO.Path.Combine( OUT, name + ".png" ), bmp.ToPng() );
	camGo.Destroy();
	log.AppendLine( $"{name}.png" );
}

// 1. Props lineup: floor, then ATM, counter, shelf, wall sign, lot sign, bollard, ambulance, service van, buggy.
var scene = new Scene();
using ( scene.Push() )
{
	Lights();
	Prop( "models/dev/box.vmdl", new Vector3( 0, 0, -50 ), 0, 1, null ).WorldScale = new Vector3( 30, 30, 1 );
	float y = 420;
	Prop( "models/drn/atm/atm.vmdl", new Vector3( 0, y, 0 ) ); y -= 70;
	Prop( "models/drn/store/counter.vmdl", new Vector3( -12, y, 0 ) ); y -= 80;
	Prop( "models/drn/store/shelf.vmdl", new Vector3( 0, y, 0 ) ); y -= 60;
	Prop( "models/drn/store/sign.vmdl", new Vector3( -1, y, 60 ) ); y -= 50;
	Prop( "models/drn/store/lot_sign.vmdl", new Vector3( 0, y, 0 ) ); y -= 30;
	Prop( "models/drn/store/lot_bollard.vmdl", new Vector3( 0, y, 0 ) ); y -= 90;
	Prop( "models/drn/comms/mailbox.vmdl", new Vector3( 0, y, 0 ) ); y -= 140;
	Prop( "models/drn/comms/bulletin_board.vmdl", new Vector3( 0, y, 0 ) ); y -= 130;
	Prop( "models/drn/cash/cash_bundle.vmdl", new Vector3( 20, y, 0 ) ); Prop( "models/drn/police/handcuffs.vmdl", new Vector3( 20, y - 20, 0 ) ); Prop( "models/drn/police/baton.vmdl", new Vector3( 10, y - 50, 0 ) ); y -= 90;
	Prop( "models/drn/vehicles/ambulance.vmdl", new Vector3( 0, y - 40, 0 ), 30 ); y -= 230;
	Prop( "models/drn/vehicles/service_van.vmdl", new Vector3( 0, y - 40, 0 ), 30 ); y -= 230;
	try
	{
		var buggy = GameObject.Clone( "vehicles/buggy/buggy.prefab" );
		buggy.WorldPosition = new Vector3( 0, y - 40, 10 ); buggy.WorldRotation = Rotation.FromYaw( 30 );
		log.AppendLine( "buggy cloned" );
	}
	catch ( Exception e ) { log.AppendLine( $"buggy: {e.Message}" ); }
	Shot( "props-lineup-wide", new Vector3( 900, -120, 260 ), new Vector3( 0, -120, 40 ), 70 );
	Shot( "props-store-close", new Vector3( 240, 260, 110 ), new Vector3( 0, 260, 40 ), 60 );
	Shot( "props-vehicles-close", new Vector3( 520, -560, 160 ), new Vector3( 0, -560, 50 ), 60 );
	// Settings' driveable prefabs (005d61f) on the rigged *_drive models: wheels must touch the floor (Z 0), body clear.
	foreach ( var (path, at) in new[] { ("prefabs/drn/vehicles/ambulance.prefab", new Vector3( 300, 420, 0 )), ("prefabs/drn/vehicles/service_van.prefab", new Vector3( 300, 120, 0 )) } )
	{
		try { var v = GameObject.Clone( path ); v.WorldPosition = at; v.WorldRotation = Rotation.FromYaw( 90 ); log.AppendLine( $"{path} cloned, {v.Components.GetAll().Count()} components" ); }
		catch ( Exception e ) { log.AppendLine( $"{path}: {e.Message}" ); }
	}
	await Task.Delay( 1500 );
	Shot( "vehicles-drive-side", new Vector3( 760, 270, 20 ), new Vector3( 300, 270, 20 ), 50 );
	Shot( "vehicles-drive-wide", new Vector3( 760, 270, 180 ), new Vector3( 300, 270, 40 ), 60 );
}
scene.Destroy();

// 2. NPC lineup, each facing the camera (+X), dressed by its Dresser.
scene = new Scene();
using ( scene.Push() )
{
	Lights();
	Prop( "models/dev/box.vmdl", new Vector3( 0, 0, -50 ), 0, 1, null ).WorldScale = new Vector3( 20, 20, 1 );
	var ids = new[] { "clerk", "teller", "greeter", "mechanic", "doctor", "nurse", "paramedic", "dispatcher", "taxi_driver", "police_officer", "resident" };
	for ( int i = 0; i < ids.Length; i++ )
	{
		try
		{
			var go = GameObject.Clone( $"prefabs/drn/npc/outfit_{ids[i]}.prefab" );
			go.WorldPosition = new Vector3( 0, ( ids.Length / 2 - i ) * 40, 0 ); go.WorldRotation = Rotation.FromYaw( 0 );
			var d = go.Components.GetInDescendantsOrSelf<Dresser>();
			if ( d is not null ) { var t = d.GetType().GetMethod( "Apply", Type.EmptyTypes )?.Invoke( d, null ); if ( t is Task task ) await task; }
		}
		catch ( Exception e ) { log.AppendLine( $"npc {ids[i]}: {e.Message}" ); }
	}
	await Task.Delay( 500 );
	Shot( "npc-lineup", new Vector3( 520, 0, 80 ), new Vector3( 0, 0, 40 ), 55 );
	Shot( "npc-lineup-left", new Vector3( 260, 130, 70 ), new Vector3( 0, 130, 40 ), 50 );
}
scene.Destroy();

// 3. Window materials on boxes: frame (vertex tint white here), opaque glass, interior card.
scene = new Scene();
using ( scene.Push() )
{
	Lights();
	var mats = new[] { "materials/drn/window/frame.vmat", "materials/drn/window/glass.vmat", "materials/drn/window/interior.vmat" };
	for ( int i = 0; i < mats.Length; i++ )
	{
		var go = Prop( "models/dev/box.vmdl", new Vector3( 0, ( 1 - i ) * 70, 40 ), 0, 1, mats[i] );
		go.WorldScale = new Vector3( 0.2f, 1.2f, 1.6f );
	}
	Shot( "window-materials", new Vector3( 260, 40, 80 ), new Vector3( 0, 0, 40 ), 60 );
}
scene.Destroy();
return log.ToString();
