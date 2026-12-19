// Assets: top-down overview image of the downtown map for UI City's map tab (R-37), if the map ships none.
// Loads the map into a scratch scene, renders it orthographically straight down, writes a PNG and a JSON with the world
// mapping. Image up = world +X, image right = world -Y (camera yaw 0, pitch 90).
var OUT = @"C:\Users\ZacharyR\Documents\S&Box\darkrp_next\Assets\textures\drn\map";
System.IO.Directory.CreateDirectory( OUT );
const int Size = 2048;
var log = new System.Text.StringBuilder();
var scene = new Scene();
using ( scene.Push() )
{
	var mapGo = new GameObject( true, "map" );
	var map = mapGo.Components.Create<MapInstance>();
	map.MapName = "thieves.rpdowntown3t";
	for ( int i = 0; i < 600 && !map.IsLoaded; i++ ) await Task.Delay( 100 );
	if ( !map.IsLoaded ) { scene.Destroy(); return "map did not load within 60 s"; }
	await Task.Delay( 1500 );
	var b = map.Bounds;
	log.AppendLine( $"bounds {b.Mins} .. {b.Maxs}" );

	var amb = new GameObject( true, "amb" ).Components.Create<AmbientLight>();
	amb.Color = new Color( 0.35f, 0.36f, 0.4f );
	var sun = new GameObject( true, "sun" ).Components.Create<DirectionalLight>();
	sun.WorldRotation = Rotation.From( 60, 120, 0 ); sun.LightColor = Color.White * 1.6f; sun.Shadows = true;

	var c = b.Center; var extent = MathF.Max( b.Size.x, b.Size.y );
	var camGo = new GameObject( true, "cam" );
	var cam = camGo.Components.Create<CameraComponent>();
	camGo.WorldPosition = new Vector3( c.x, c.y, b.Maxs.z + 256 );
	camGo.WorldRotation = Rotation.From( 90, 0, 0 );
	cam.Orthographic = true; cam.OrthographicHeight = extent;
	cam.ZNear = 1; cam.ZFar = b.Size.z + 1024;
	cam.BackgroundColor = new Color( 0.08f, 0.09f, 0.1f );
	cam.ClearFlags = ClearFlags.Color | ClearFlags.Depth | ClearFlags.Stencil;
	var bmp = new Bitmap( Size, Size );
	cam.RenderToBitmap( bmp );
	System.IO.File.WriteAllBytes( System.IO.Path.Combine( OUT, "downtown_overview.png" ), bmp.ToPng() );

	var inv = System.Globalization.CultureInfo.InvariantCulture;
	var json = "{\n" +
		"  \"map\": \"thieves.rpdowntown3t\",\n" +
		$"  \"image\": \"textures/drn/map/downtown_overview.png\",\n  \"imageSize\": {Size},\n" +
		$"  \"centerX\": {c.x.ToString( inv )},\n  \"centerY\": {c.y.ToString( inv )},\n  \"worldSize\": {extent.ToString( inv )},\n" +
		"  \"orientation\": \"image up = world +X, image right = world -Y\",\n" +
		"  \"pixel\": \"px = (0.5 - (y - centerY) / worldSize) * imageSize; py = (0.5 - (x - centerX) / worldSize) * imageSize\"\n}\n";
	System.IO.File.WriteAllText( System.IO.Path.Combine( OUT, "downtown_overview.json" ), json );
	log.AppendLine( $"centre {c}, extent {extent}" );
}
scene.Destroy();
return log.ToString();
