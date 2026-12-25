// Client: Sandbox's own requests, sent directly as a modified client would, past every check our menus and tools make first.
// @MODE@: known | spawn | spawner | duplicator | forged | copy. @ID@ an object (known: several, comma separated), @ARG@ the request's text or a component.
var mode = "@MODE@"; var arg = "@ARG@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var game = typeof( Player ).Assembly;
System.Type Named( string name ) => game.GetTypes().First( t => t.Name == name );
System.Reflection.MethodInfo Method( System.Type type, string name, int count ) => type.GetMethods( bf ).First( m => m.Name == name && m.GetParameters().Length == count );
GameObject Find( string id ) => Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == id );
if ( mode == "known" ) return "@ID@".Split( ',' ).FirstOrDefault( id => Find( id ) is not null ) ?? "none";
var me = Player.FindLocalPlayer(); if ( me is null ) return "ERR no player";
var bag = me.GetComponent<PlayerInventory>(); var refusals = Named( "DrnBuildRefusals" );
try
{
	bag.SwitchWeapon( bag.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 700 );
	var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
	var pick = Method( gun.GetType(), "SetToolMode", 1 );
	// Not Blueprint: with it out a dupe is judged by its contents instead.
	pick.Invoke( gun, new object[] { "ColourTool" } ); await Task.Delay( 1500 );
	var before = (double)RealTime.Now;
	void Dupe( Component tool )
	{
		var target = Find( "@ID@" ) ?? throw new Exception( "no such object" );
		Method( tool.GetType(), "MakeCopy", 4 ).Invoke( tool, new object[] { target, new Transform( target.WorldPosition ), false, 1 } );
	}
	switch ( mode )
	{
		case "spawn": Method( Named( "GameManager" ), "RequestSpawn", 3 ).Invoke( null, new object[] { arg, null, false } ); break;
		case "spawner": var parts = arg.Split( ':', 2 ); Method( Named( "Toolgun" ), "SetSpawner", 3 ).Invoke( null, new object[] { parts[0], parts[1], null } ); break;
		case "duplicator": pick.Invoke( gun, new object[] { "DuplicatorTool" } ); break;
		// A duplicator the client gave itself: copy, a copy of its own making, and a paste.
		case "forged":
			var forged = gun.Components.Create( Game.TypeLibrary.GetType( "DuplicatorTool" ), false );
			Dupe( forged ); await Task.Delay( 800 );
			Method( forged.GetType(), "SendCopy", 1 ).Invoke( forged, new object[] { "{\"Objects\":[]}" } );
			Method( forged.GetType(), "Duplicate", 1 ).Invoke( forged, new object[] { new Transform( me.WorldPosition + Vector3.Up * 60 ) } );
			await Task.Delay( 1500 ); if ( forged.IsValid() ) forged.Destroy(); break;
		// The same request on a duplicator the server really has (sandbox-state.cs "lend").
		case "copy":
			Dupe( Game.ActiveScene.GetAllObjects( true ).SelectMany( g => g.GetComponents<Component>( true ) ).FirstOrDefault( c => c.Id.ToString() == arg ) ?? throw new Exception( "the lent duplicator is not here" ) ); break;
		default: return "ERR unknown mode";
	}
	await Task.Delay( 3000 );
	return "sent; told=" + (System.Convert.ToDouble( refusals.GetProperty( "LastAt", bf ).GetValue( null ) ) > before ? refusals.GetProperty( "Last", bf ).GetValue( null ) : "nothing");
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
