// @STEP@ = 'aim' stands still and looks at clear level ground 450-600 units away, ready for "start".
// @STEP@ = 'arrive' walks (moves) to 70 units from the drop @X@ @Y@ @Z@ and looks at it, ready for "deliver".
var me = Player.FindLocalPlayer(); var scene = Game.ActiveScene;
if ( "@STEP@" == "aim" )
{
	var eye = me.EyeTransform.Position;
	foreach ( var pitch in new[] { 8f, 10f, 6f, 12f } )
		for ( var yaw = 0; yaw < 360; yaw += 10 )
		{
			var hit = scene.Trace.Ray( eye, eye + new Angles( pitch, yaw, 0 ).ToRotation().Forward * 901 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
			// The host also refuses anything but the static map.
			if ( !hit.Hit || hit.StartedSolid || hit.Normal.z < 0.7f || !hit.Body.IsValid() || hit.Body.BodyType != PhysicsBodyType.Static ) continue;
			var distance = eye.Distance( hit.HitPosition );
			if ( distance < 320 || distance > 880 ) continue;
			me.Controller.EyeAngles = new Angles( pitch, yaw, 0 ); await Task.Delay( 900 );
			return $"aimed {distance:0} units away";
		}
	return "no clear ground";
}
float Number( string text ) => float.Parse( text, System.Globalization.CultureInfo.InvariantCulture );
var drop = new Vector3( Number( "@X@" ), Number( "@Y@" ), Number( "@Z@" ) );
for ( var yaw = 0; yaw < 360; yaw += 20 )
{
	var from = drop + Rotation.FromYaw( yaw ).Forward * 70 + Vector3.Up * 40;
	var ground = scene.Trace.Ray( from, from + Vector3.Down * 120 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
	if ( !ground.Hit || ground.StartedSolid ) continue;
	me.WorldPosition = ground.HitPosition + Vector3.Up * 2; await Task.Delay( 900 );
	var eye = me.EyeTransform.Position;
	var seen = scene.Trace.Ray( eye, eye + (drop - eye).Normal * 300 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
	if ( !seen.Hit || seen.HitPosition.Distance( drop ) > 30 ) continue;
	me.Controller.EyeAngles = Rotation.LookAt( drop - eye ).Angles(); await Task.Delay( 900 );
	return "at the drop";
}
return "cannot stand beside the drop";
