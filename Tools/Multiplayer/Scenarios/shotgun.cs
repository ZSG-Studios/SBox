// The shotgun. @MODE@: give (server, to the account @WHO@, with shells); hold, fire (@COUNT@ shots), reload (starts one and answers at
// once), measure (reloads and times every shell), state (client).
var mode = "@MODE@"; var inv = System.Globalization.CultureInfo.InvariantCulture;
if ( mode == "give" )
{
	var to = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value.ToString() == "@WHO@" );
	if ( to is null ) return "ERR no such player";
	var store = to.GetComponent<PlayerInventory>();
	var took = store.Pickup( "weapons/shotgun/shotgun.prefab", false );
	var mine = store.Weapons.OfType<ShotgunWeapon>().FirstOrDefault();
	if ( mine is null ) return "ERR not taken: " + took;
	store.GiveAmmo( mine.PrimaryAmmoType, 24 );
	return $"given shells={mine.Ammo1} clip={mine.Clip1} of {mine.PrimaryClipSize}";
}
var me = Player.FindLocalPlayer(); var bag = me?.GetComponent<PlayerInventory>();
var gun = bag?.Weapons.OfType<ShotgunWeapon>().FirstOrDefault(); if ( gun is null ) return "ERR no shotgun";
string State() => $"clip={gun.Clip1} shells={gun.Ammo1} reloading={gun.IsReloading} holding={bag.ActiveWeapon == gun}";
if ( mode == "hold" ) { bag.SwitchWeapon( gun ); await Task.Delay( 1200 ); }
if ( mode == "fire" )
{
	var fired = 0;
	for ( var i = 0; i < int.Parse( "@COUNT@" ); i++ ) { if ( gun.FirePrimary() ) fired++; await Task.Delay( 700 ); }
	return $"fired={fired} {State()}";
}
if ( mode == "reload" ) { gun.Reload(); return "asked"; }
if ( mode == "measure" )
{
	var clock = System.Diagnostics.Stopwatch.StartNew(); var clip = gun.Clip1; var shells = new List<string>();
	gun.Reload();
	while ( !gun.IsReloading && clock.Elapsed.TotalSeconds < 2 ) await Task.Delay( 10 );
	if ( !gun.IsReloading ) return "ERR the reload did not start; " + State();
	clock.Restart();
	while ( gun.IsReloading && clock.Elapsed.TotalSeconds < 15 )
	{
		if ( gun.Clip1 != clip ) { clip = gun.Clip1; shells.Add( clock.Elapsed.TotalSeconds.ToString( "0.00", inv ) ); }
		await Task.Delay( 10 );
	}
	if ( gun.Clip1 != clip ) shells.Add( clock.Elapsed.TotalSeconds.ToString( "0.00", inv ) );
	return string.Format( inv, "shells in at {0}; took={1:0.00} first={2:0.00} next={3:0.00} {4}", string.Join( ",", shells ), clock.Elapsed.TotalSeconds, gun.ReloadStartTime, gun.ReloadTime, State() );
}
return State();
