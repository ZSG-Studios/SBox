// Renders each weapon world model in its own scene against black and white, recovers alpha, saves PNGs.
var outDir = @"C:\Users\ZacharyR\AppData\Local\Temp\claude\s\685532906028\scratchpad\icons2";
System.IO.Directory.CreateDirectory( outDir );
var jobs = new (string name, string model, int yaw)[] {
	("ar_4_icon", "weapons/m4a1/w_m4a1.vmdl", 0), ("sg_5_icon", "weapons/mp5/w_mp5.vmdl", 0), ("spaghelli_m4_icon", "weapons/shotgun/w_spaghellim4.vmdl", 0),
	("m700_icon", "weapons/m700/w_m700.vmdl", 0), ("up_45_icon", "weapons/usp/w_usp.vmdl", 0), ("heritage__45_icon", "weapons/1911/w_1911.vmdl", 0),
	("ironwood__357_icon", "weapons/magnum/w_magnum.vmdl", 0), ("crowbar_icon", "weapons/crowbar/w_crowbar.vmdl", 0), ("grenade_icon", "weapons/grenade/w_he_grenade.vmdl", 0),
	("physgun_icon", "weapons/physgun/w_physgun.vmdl", 0), ("toolgun_icon", "weapons/toolgun/w_toolgun.vmdl", 0), ("ashford_r_7_icon", "weapons/rpg/w_recoillessrifle.vmdl", 0),
	("camera_icon", "weapons/camera/camera_film.vmdl", 65) };
var log = new System.Text.StringBuilder();
foreach ( var (name, path, yaw0) in jobs )
{
	try
	{
		var model = Model.Load( path );
		if ( model == null || model.IsError ) { log.AppendLine( $"{name}: model missing {path}" ); continue; }
		var scene = new Scene();
		using ( scene.Push() )
		{
			var go = new GameObject( true, "w" );
			var mr = go.Components.Create<SkinnedModelRenderer>();
			mr.Model = model;
			var b = model.Bounds;
			// Longest horizontal axis faces the camera's right.
			var size = b.Size;
			var rot = size.x >= size.y ? Rotation.Identity : Rotation.FromYaw( 90 );
			if ( size.z > MathF.Max( size.x, size.y ) ) rot = ( size.x >= size.y ? Rotation.Identity : Rotation.FromYaw( 90 ) ) * Rotation.FromPitch( 90 );
			var yaw = yaw0; var ctr = b.Center; var span = MathF.Max( size.x, MathF.Max( size.y, size.z ) );

			var camGo = new GameObject( true, "cam" );
			var cam = camGo.Components.Create<CameraComponent>();
			cam.Orthographic = true;
			var longest = MathF.Max( size.x, size.y );
			var tall = size.z;
			// Fit into 512x256 with ~6% margin.
			var h = span * 1.2f;
			cam.OrthographicHeight = h;
			var dir = Rotation.FromYaw( yaw ) * new Vector3( 0, 1, 0 ); camGo.WorldPosition = ctr - dir * 500; camGo.WorldRotation = Rotation.LookAt( dir );
			cam.ZNear = 1; cam.ZFar = 2000;
			cam.ClearFlags = ClearFlags.Color | ClearFlags.Depth | ClearFlags.Stencil;

			var sun = new GameObject( true, "sun" ).Components.Create<DirectionalLight>();
			sun.WorldRotation = Rotation.From( 45, 60, 0 );
			sun.LightColor = Color.White * 2.2f;
			var fill = new GameObject( true, "fill" ).Components.Create<DirectionalLight>();
			fill.WorldRotation = Rotation.From( 30, 200, 0 );
			fill.LightColor = Color.White * 0.9f;
			fill.Shadows = false; sun.Shadows = false;
			var amb = new GameObject( true, "amb" ).Components.Create<AmbientLight>();
			amb.Color = new Color( 0.55f, 0.55f, 0.6f );

			Bitmap Shot( Color bg )
			{
				cam.BackgroundColor = bg;
				var bmp = new Bitmap( 2048, 1024 );
				cam.RenderToBitmap( bmp );
				return bmp;
			}
			var black = Shot( Color.Black );
			var white = Shot( Color.White );
			var pb = black.GetPixels32(); var pw = white.GetPixels32();
			var outBmp = new Bitmap( 2048, 1024 );
						for ( int i = 0; i < pb.Length; i++ )
			{
				var k = pb[i]; var w = pw[i];
				float a = 1f - ( ( w.r - k.r ) + ( w.g - k.g ) + ( w.b - k.b ) ) / ( 3f * 255f );
				a = Math.Clamp( a, 0f, 1f );
				float inv = a > 0.004f ? 1f / a : 0;
				outBmp.SetPixel( i % 2048, i / 2048, new Color( Math.Min( k.r * inv, 255f ) / 255f, Math.Min( k.g * inv, 255f ) / 255f, Math.Min( k.b * inv, 255f ) / 255f, a ) );
			}
			System.IO.File.WriteAllBytes( System.IO.Path.Combine( outDir, name + ".raw.png" ), outBmp.ToPng() );
			log.AppendLine( $"{name}: ok bounds {size}" );
		}
		scene.Destroy();
	}
	catch ( Exception e ) { log.AppendLine( $"{name}: {e.GetType().Name} {e.Message}" ); }
}
return log.ToString();
