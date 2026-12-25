// Client: does something that brings an add-on's own notice, and answers every message that was on the list and drawn while it ran.
// @MODE@: look (only watches, 2 s) | wield @ARG@ (a weapon type) | keys (unlock, lock, lock again) | rate (Surface on @ID@, 14 times at once).
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var me = Player.FindLocalPlayer(); if ( me is null ) return "ERR no player";
var bag = me.GetComponent<PlayerInventory>();
object Read( object on, string name ) => on.GetType().GetProperty( name, bf )?.GetValue( on );
var queue = System.AppDomain.CurrentDomain.GetAssemblies().Reverse().Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == "DrnNotify" ); } catch { return null; } } )
	.First( t => t is not null ).GetField( "Queue", bf ).GetValue( null );
var listed = new List<string>(); var drawn = new List<string>(); var watching = true;
async Task Watch()
{
	while ( watching )
	{
		foreach ( var card in ((System.Collections.IEnumerable)Read( queue, "Cards" )).Cast<object>().Select( c => (string)Read( c, "Title" ) ) )
			if ( !listed.Contains( card ) ) listed.Add( card );
		foreach ( var text in Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( s => s.GetPanel() ).Where( p => p is not null ).SelectMany( p => p.Descendants )
			.Where( p => p.IsVisible && p.GetType().Name.Contains( "Notice" ) ).SelectMany( p => p.Descendants.OfType<Sandbox.UI.Label>() ).Where( l => l.IsVisible ).Select( l => l.Text ) )
			if ( !drawn.Contains( text ) ) drawn.Add( text );
		await Task.Delay( 50 );
	}
}
async Task<BaseSandboxWeapon> Wield( string type )
{
	var weapon = bag.Weapons.FirstOrDefault( w => w.IsValid() && w.GetType().Name == type ) as BaseSandboxWeapon ?? throw new Exception( "not carried: " + type );
	bag.SwitchWeapon( weapon ); await Task.Delay( 1500 );
	return bag.ActiveWeapon == weapon ? weapon : throw new Exception( "could not hold " + type );
}
try
{
	if ( mode == "wield" ) { await Wield( "@ARG@" ); return "holding @ARG@"; }
	BaseSandboxWeapon keys = null; Component tool = null;
	if ( mode == "keys" ) keys = await Wield( "AccessKeysWeapon" );
	if ( mode == "rate" ) tool = me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "SurfaceTool" ) ?? throw new Exception( "no SurfaceTool in hand" );
	var watch = Watch();
	if ( mode == "keys" )
		foreach ( var locking in new[] { false, true, true } ) { keys.GetType().GetMethod( "Turn", bf ).Invoke( keys, new object[] { locking } ); await Task.Delay( 1200 ); }
	if ( mode == "rate" )
	{
		var target = Game.ActiveScene.GetAllObjects( true ).First( g => g.Id.ToString() == "@ID@" );
		var settings = tool.GetType().GetMethod( "Settings", bf ).Invoke( tool, null );
		settings.GetType().GetProperty( "Tint" ).SetValue( settings, Color.Green );
		var text = (string)settings.GetType().GetMethod( "Write" ).Invoke( settings, null );
		for ( var i = 0; i < 14; i++ ) tool.GetType().GetMethod( "Apply", bf ).Invoke( tool, new object[] { target, text, 0, "" } );
	}
	await Task.Delay( 2000 );
	watching = false; await watch;
	return $"listed={string.Join( " / ", listed )}; drawn={string.Join( " / ", drawn )}";
}
catch ( System.Exception e ) { watching = false; return "ERR " + (e.InnerException ?? e).Message; }
