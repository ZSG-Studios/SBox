// Server: can a player copy a bought car? @MODE@ tools: what is on the tool guns of @WHO@ (account), Sandbox's duplicator above all.
// @MODE@ guard: whether @TARGET@ is kept (bought or stored), and whether Blueprint's guard lets @WHO@ (account or "host") copy it.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.FlattenHierarchy;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( x => { try { return x.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
bool Is( Component c, string name ) { for ( var t = c?.GetType(); t is not null; t = t.BaseType ) if ( t.Name == name ) return true; return false; }
var scene = Game.ActiveScene;
var caller = "@WHO@" == "host" ? Connection.Host : Connection.All.FirstOrDefault( c => c.SteamId.Value.ToString() == "@WHO@" );
if ( caller is null ) return "ERR no such player";
try
{
	if ( "@MODE@" == "tools" )
	{
		var player = scene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner == caller );
		if ( player is null ) return "ERR no player";
		var parts = player.GameObject.GetComponentsInChildren<Component>( true ).ToList();
		var modes = parts.Where( c => Is( c, "ToolMode" ) ).ToList();
		var on = modes.Where( c => c.Enabled ).Select( c => c.GetType().Name );
		return $"guns={parts.Count( c => Is( c, "Toolgun" ) )} modes={modes.Count} on={string.Join( "+", on )} duplicator={modes.Count( c => Is( c, "DuplicatorTool" ) )}";
	}
	var target = scene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@TARGET@" );
	if ( target is null ) return "ERR no such object";
	var kept = Named( "DrnSafeguardBridge" )?.GetMethod( "Kept", bf );
	var allows = Named( "BlueprintBuildGuard" )?.GetMethod( "Allows", bf );
	if ( kept is null || allows is null ) return "ERR no copy rule";
	return $"kept={kept.Invoke( null, new object[] { target } )} blueprint={allows.Invoke( null, new object[] { caller, target, true } )}";
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
