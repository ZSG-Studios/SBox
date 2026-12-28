// Client: a Blueprint dupe on disk. @MODE@ save writes the one held now to @PATH@; load holds the one in @PATH@ the way the library does.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var me = Player.FindLocalPlayer(); var bag = me.GetComponent<PlayerInventory>();
try
{
	bag.SwitchWeapon( bag.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 700 );
	var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
	gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { "BlueprintTool" } ); await Task.Delay( 1500 );
	var tool = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "BlueprintTool" );
	object Held() { var board = tool.GetType().GetProperty( "Clipboard", bf ).GetValue( tool ); return board.GetType().GetProperty( "Data", bf ).GetValue( board ); }
	object Of( object data, string name ) => data?.GetType().GetProperty( name, bf ).GetValue( data );
	if ( "@MODE@" == "save" )
	{
		if ( Of( Held(), "Text" ) is not string text || text.Length == 0 ) return "ERR nothing held";
		System.IO.File.WriteAllText( @"@PATH@", text );
		return $"saved objects={Of( Held(), "Count" )}";
	}
	var refused = tool.GetType().GetMethod( "Use", bf ).Invoke( tool, new object[] { System.IO.File.ReadAllText( @"@PATH@" ) } );
	if ( refused is not null ) return "ERR refused: " + refused;
	for ( var i = 0; i < 60 && Held() is null; i++ ) await Task.Delay( 200 );
	return Held() is null ? "ERR the host did not accept it" : $"held objects={Of( Held(), "Count" )}";
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
