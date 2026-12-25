// Sounds that start on the server. @MODE@ listen (client, @SECONDS@ s): the files that began to play here, with the time since the call.
// Server: gunshot (a shotgun nobody holds fires upward beside @WHO@), door (moves the door @ID@), button (@WHO@ presses the Circuit button).
var mode = "@MODE@"; var scene = Game.ActiveScene;
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
if ( mode == "listen" )
{
	var clock = System.Diagnostics.Stopwatch.StartNew(); var old = new List<SoundHandle>(); SoundHandle.GetActive( old );
	var known = new HashSet<SoundHandle>( old ); var heard = new List<string>();
	while ( clock.Elapsed.TotalSeconds < int.Parse( "@SECONDS@" ) )
	{
		var now = new List<SoundHandle>(); SoundHandle.GetActive( now );
		foreach ( var one in now ) if ( known.Add( one ) ) heard.Add( $"{one.SoundFile?.ResourcePath ?? one.Name}@{clock.Elapsed.TotalSeconds.ToString( "0.0", System.Globalization.CultureInfo.InvariantCulture )}" );
		await Task.Delay( 5 );
	}
	return $"HEARD {heard.Count}: {string.Join( " ", heard )}";
}
var who = scene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value.ToString() == "@WHO@" );
if ( mode == "gunshot" )
{
	if ( who is null ) return "ERR no such player";
	var prefab = GameObject.GetPrefab( "weapons/shotgun/shotgun.prefab" ); if ( prefab is null ) return "ERR no prefab";
	var loose = prefab.Clone( new Transform( who.WorldPosition + Vector3.Up * 160, Rotation.FromPitch( -90 ) ) );
	loose.NetworkSpawn( null ); await Task.Delay( 150 );   // still falling: on the ground it would be picked up
	var gun = loose.GetComponent<ShotgunWeapon>( true ); var why = gun.IsValid() ? $"next={gun.NextPrimaryFire} reloading={gun.IsReloading} held={gun.IsHeld} ammo={gun.HasPrimaryAmmo()}" : "gone"; var fired = gun.IsValid() && gun.FirePrimary();
	await Task.Delay( 1500 ); if ( loose.IsValid() ) loose.Destroy();
	return $"fired={fired} {why}";
}
if ( mode == "door" )
{
	var door = scene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" )?.GetComponents<Component>( true ).FirstOrDefault( c => c.GetType().Name == "DowntownDoor" );
	if ( door is null ) return "ERR no door";
	door.GetType().GetMethod( "Move", bf ).Invoke( door, new object[] { null, false } );
	return "moved";
}
if ( mode == "button" )
{
	var button = scene.GetAllObjects( true ).SelectMany( g => g.GetComponents<Component>( true ) ).LastOrDefault( c => c.GetType().Name == "CircuitButton" );
	if ( button is null ) return "ERR no button";
	var press = button.GetType().GetMethod( "PressFrom", bf ); bool On() => (bool)button.GetType().GetProperty( "IsOn", bf ).GetValue( button );
	press.Invoke( button, new object[] { who?.Network.Owner, true } ); var on = On();
	await Task.Delay( 500 ); press.Invoke( button, new object[] { who?.Network.Owner, false } );
	return $"pressed on={on}";
}
return "ERR unknown mode";
