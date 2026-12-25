// The Kestrel turret. @MODE@: spot (server) finds open ground for the turret and a player it can see; state (server);
// where (server); go, feed, hold, operate (client). @AT@ a position "x,y,z", @LOOK@ one to look at, @ARG@ the mode's own argument.
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene; var inv = System.Globalization.CultureInfo.InvariantCulture;
object Read( object on, string name ) => on.GetType().GetProperty( name, bf )?.GetValue( on ) ?? on.GetType().GetField( name, bf )?.GetValue( on );
Vector3 Point( string text ) { var n = text.Split( ',' ).Select( x => float.Parse( x, inv ) ).ToArray(); return new Vector3( n[0], n[1], n[2] ); }
string Say( Vector3 p ) => string.Format( inv, "{0:0.#},{1:0.#},{2:0.#}", p.x, p.y, p.z );
Component[] Turrets() => scene.GetAllObjects( true ).SelectMany( g => g.GetComponents<Component>( true ) ).Where( c => c.GetType().Name == "KestrelTurret" ).ToArray();
if ( mode == "spot" )
{
	// A standing place with room, or null.
	Vector3? Floor( Vector3 at )
	{
		var hit = scene.Trace.Ray( at + Vector3.Up * 60, at + Vector3.Down * 150 ).WithoutTags( "player", "trigger" ).Run();
		if ( !hit.Hit || hit.StartedSolid || hit.Normal.z < 0.98f ) return null;
		var room = scene.Trace.Box( new BBox( new Vector3( -20, -20, 6 ), new Vector3( 20, 20, 76 ) ), hit.HitPosition, hit.HitPosition + Vector3.Up ).WithoutTags( "trigger" ).Run();
		return room.Hit || room.StartedSolid ? null : hit.HitPosition;
	}
	bool Clear( Vector3 a, Vector3 b ) { var t = scene.Trace.Sphere( 12, a, b ).WithoutTags( "trigger" ).Run(); return !t.Hit && !t.StartedSolid; }
	foreach ( var from in scene.GetAllComponents<Player>().Select( p => p.WorldPosition ).ToArray() )
		for ( var ring = 0; ring <= 1500; ring += 150 )
			for ( var turn = 0; turn < 360; turn += ring == 0 ? 360 : 30 )
			{
				if ( Floor( from + Rotation.FromYaw( turn ).Forward * ring ) is not { } gun ) continue;
				for ( var yaw = 0; yaw < 360; yaw += 15 )
				{
					var way = Rotation.FromYaw( yaw ).Forward;
					// The owner stands 70 units behind the turret, the target in front of it.
					if ( Floor( gun - way * 70 ) is not { } owner || Math.Abs( owner.z - gun.z ) > 8 ) continue;
					foreach ( var far in new[] { 750f, 900f, 650f } )
						if ( Floor( gun + way * far ) is { } goal && Math.Abs( goal.z - gun.z ) < 40 && Clear( gun + Vector3.Up * 50, goal + Vector3.Up * 50 ) && Clear( gun + Vector3.Up * 30, goal + Vector3.Up * 50 ) )
							return $"{Say( owner )} {Say( gun )} {Say( goal )}";
				}
			}
	return "none";
}
if ( mode == "state" )
{
	var all = Turrets();
	return $"count={all.Length} " + string.Join( " | ", all.Select( t =>
	{
		var gun = Read( t, "Gun" ) as Component; var owner = t.GameObject.Root.GetComponent<Ownable>( true )?.Owner;
		return $"owner={owner?.SteamId.Value} enabled={t.Enabled} armed={Read( t, "Armed" )} tracking={Read( t, "Tracking" )} mode={Read( t, "Mode" )} gun={(gun.IsValid() ? gun.GameObject.Name : "none")} health={Read( t, "Health" )} at={Say( t.WorldPosition )}";
	} ) );
}
// Server: how far player @ARG@ stands from @AT@, level distance.
if ( mode == "where" )
	return scene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value.ToString() == "@ARG@" ) is { } who
		? $"off={(int)(who.WorldPosition - Point( "@AT@" )).WithZ( 0 ).Length} at {Say( who.WorldPosition )}" : "no such player";
var me = Player.FindLocalPlayer(); if ( me is null ) return "no player";
if ( mode == "go" )
{
	me.WorldPosition = Point( "@AT@" ) + Vector3.Up * 2;
	me.Controller.EyeAngles = Rotation.LookAt( Point( "@LOOK@" ) - (me.WorldPosition + Vector3.Up * 64) ).Angles();
	await Task.Delay( 900 );
	// With "turret" as the argument the eyes go to the middle of the turret from where the player really stands.
	var aim = "none";
	if ( "@ARG@" == "turret" && Turrets().FirstOrDefault() is { } goal )
	{
		me.Controller.EyeAngles = Rotation.LookAt( goal.GameObject.GetBounds().Center - me.EyeTransform.Position ).Angles();
		await Task.Delay( 700 );
		var eye = me.EyeTransform;
		aim = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 128f ).IgnoreGameObjectHierarchy( me.GameObject ).Run().GameObject?.Root.Name ?? "nothing";
	}
	return $"at {Say( me.WorldPosition )} aims at {aim}";
}
if ( mode == "feed" )
	return "kill messages on screen: " + string.Join( " / ", scene.GetAllComponents<ScreenPanel>().Select( s => s.GetPanel() ).Where( p => p is not null ).SelectMany( p => p.Descendants )
		.Where( p => p.GetType().Name == "DrnEliminations" && p.IsVisible ).SelectMany( p => p.Descendants.OfType<Sandbox.UI.Label>() ).Where( l => l.IsVisible ).Select( l => l.Text ) );
if ( mode == "hold" )
{
	var bag = me.GetComponent<PlayerInventory>();
	var weapon = bag.Weapons.FirstOrDefault( w => w.IsValid() && w.GetType().Name == "@ARG@" );
	if ( weapon is null ) return "not carried: " + string.Join( ", ", bag.Weapons.Select( w => w.GetType().Name ) );
	bag.SwitchWeapon( weapon ); await Task.Delay( 1200 );
	return $"holding {bag.ActiveWeapon?.GetType().Name}";
}
if ( mode == "operate" )
{
	// What Use on the turret sends. @ARG@: use | mode | detach.
	var turret = Turrets().FirstOrDefault(); if ( turret is null ) return "no turret on this client";
	turret.GetType().GetMethod( "Operate", bf ).Invoke( turret, new object[] { "@ARG@" == "detach", "@ARG@" == "mode" } );
	await Task.Delay( 900 );
	return "sent";
}
return "unknown mode";
