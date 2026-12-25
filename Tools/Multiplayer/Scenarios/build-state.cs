// Server: what building actions can change on one object. @ID@ object, @MODE@: state | grip | carry | drive | find | newgun | ram; @WHO@ account.
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene;
object Read( object on, string name ) => on.GetType().GetProperty( name, bf )?.GetValue( on ) ?? on.GetType().GetField( name, bf )?.GetValue( on );
Player Pawn( string account ) => scene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value.ToString() == account );
var go = scene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
if ( mode == "find" )
{
	// A city object and a piece of the map a player could try to drive or change, with their ids.
	string One( System.Func<GameObject, bool> of ) => scene.GetAllComponents<Prop>().Select( p => p.GameObject ).FirstOrDefault( of )?.Id.ToString() ?? "none";
	var city = scene.GetAllObjects( true ).FirstOrDefault( g => g.Tags.Has( "drn_city" ) && g.GetComponent<Rigidbody>() is { } r && r.IsValid() )?.Id.ToString() ?? "none";
	bool InMap( GameObject g ) => g.Components.Get<MapInstance>( FindMode.EverythingInSelfAndAncestors ) is not null;
	return $"city={city} mapbody={One( g => InMap( g ) && g.GetComponent<Rigidbody>().IsValid() )} mapprop={One( InMap )}";
}
if ( mode == "newgun" )
{
	// The player's toolgun is taken away and a new one is given, as a spawn or purchase would.
	var inventory = Pawn( "@WHO@" ).GetComponent<PlayerInventory>();
	inventory.Remove( inventory.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 800 );
	return "given=" + inventory.Pickup( "weapons/toolgun/toolgun.prefab", false );
}
if ( mode == "ram" )
{
	// Six seconds of a driven prop and the player in its way.
	var them = Pawn( "@WHO@" ); if ( them is null || go is null ) return "no player or object";
	var health = them.Health; var start = them.WorldPosition; var nearest = float.MaxValue; var fastest = 0f; var from = go.WorldPosition;
	for ( var i = 0; i < 120 && go.IsValid() && them.IsValid(); i++ )
	{
		nearest = Math.Min( nearest, go.GetBounds().ClosestPoint( them.WorldPosition + Vector3.Up * 36 ).Distance( them.WorldPosition + Vector3.Up * 36 ) );
		fastest = Math.Max( fastest, them.GetComponent<Rigidbody>()?.Velocity.Length ?? 0 );
		await Task.Delay( 50 );
	}
	return $"moved={(go.IsValid() ? go.WorldPosition.Distance( from ) : -1):0} nearest={nearest:0} health={health:0}->{them.Health:0} playerMoved={them.WorldPosition.Distance( start ):0} playerSpeed={fastest:0}";
}
if ( go is null ) return "gone";
var root = go.Root;
if ( mode == "grip" )
{
	var gun = Pawn( "@WHO@" )?.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "Physgun" );
	if ( gun is null ) return "no physgun";
	var check = Read( gun, "GripCheck" );
	return $"grabbing={gun.GetType().GetMethod( "IsGrabbing", bf ).Invoke( gun, new object[] { root } )} approved={Read( check, "Approved" )}";
}
if ( mode == "carry" )
{
	var carry = Pawn( "@WHO@" )?.GetComponent<PlayerCarry>();
	return "carrying=" + (carry is not null && carry.Held.IsValid() && carry.Held.Root == root);
}
if ( mode == "drive" ) return "driving=" + (Pawn( "@WHO@" ) is { } driver && driver.Driving.IsValid() && driver.Driving.Root == root);
var prop = root.GetComponentInChildren<Prop>( true ); var body = root.GetComponentInChildren<Rigidbody>( true ); var renderer = root.GetComponentInChildren<ModelRenderer>( true );
var parts = root.GetComponentsInChildren<Component>( true ).Select( c => c.GetType().Name ).ToList();
return $"tint={prop?.Tint} material={renderer?.MaterialOverride?.ResourcePath ?? "none"} health={prop?.Health:0} axis={body?.Locking.Pitch}{body?.Locking.Yaw}{body?.Locking.Roll}"
	+ $" solid={!root.Tags.Has( "nocollide_props" )} burning={parts.Any( n => n.Contains( "Fire" ) )} surface={parts.Contains( "SurfaceState" )} driven={parts.Contains( "DrivenProp" )}";
