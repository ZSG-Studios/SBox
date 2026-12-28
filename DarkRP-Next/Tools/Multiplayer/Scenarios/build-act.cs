// One building action by the local player on one object, sent the way the tool or the inspector menu sends it.
// @ACT@ the action, @ID@ the object, @ID2@ a second one (wire). Answers "sent; told=<refusal code>; shown=<messages this action brought,
// a repeat counted again>; drawn=<how many of them are visible labels>; reads=<notices on screen>". Drawn needs Enter-Focus.
var act = "@ACT@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
object Read( object on, string name ) => on.GetType().GetProperty( name, bf )?.GetValue( on ) ?? on.GetType().GetField( name, bf )?.GetValue( on );
GameObject Find( string id ) => Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == id );
var me = Player.FindLocalPlayer(); var root = Find( "@ID@" );
if ( root is null && act is not ("spawner" or "place-button" or "place-lamp" or "place-turret" or "q-turret" or "paste" or "none") ) return "no such object";
var inventory = me.GetComponent<PlayerInventory>();
var refusals = Named( "DrnBuildRefusals" ); var queue = Named( "DrnNotify" ).GetField( "Queue", bf ).GetValue( null );
List<object> Cards() => ((System.Collections.IEnumerable)Read( queue, "Cards" )).Cast<object>().ToList();

async Task<Component> Tool( string name )
{
	inventory.SwitchWeapon( inventory.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 700 );
	var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
	gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { name } ); await Task.Delay( 900 );
	return me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == name ) ?? throw new Exception( "no " + name );
}
System.Reflection.MethodInfo Method( Component on, string name ) => on.GetType().GetMethods( bf ).First( m => m.Name == name );
object Input( System.Reflection.MethodInfo method, int at, string name ) => System.Enum.Parse( method.GetParameters()[at].ParameterType, name );
// A point on an object, or on the floor in front of the player.
object Point( System.Reflection.MethodInfo method, GameObject on, float side = 0 )
{
	var point = System.Activator.CreateInstance( method.GetParameters()[0].ParameterType );
	var at = on.IsValid() ? on.GetBounds().Center.WithZ( on.GetBounds().Maxs.z ) : Vector3.Zero;
	if ( !on.IsValid() )
	{
		var from = me.WorldPosition + Rotation.FromYaw( me.Controller.EyeAngles.yaw + side ).Forward * 90 + Vector3.Up * 50;
		var floor = Game.ActiveScene.Trace.Ray( from, from + Vector3.Down * 200 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
		if ( !floor.Hit ) throw new Exception( "no floor in front" );
		on = floor.GameObject; at = floor.HitPosition;
	}
	var local = new Transform( on.WorldTransform.PointToLocal( at ), on.WorldRotation.Inverse * Rotation.LookAt( Vector3.Up ) );
	point.GetType().GetProperty( "GameObject" ).SetValue( point, on );
	point.GetType().GetProperty( "LocalTransform" ).SetValue( point, local );
	return point;
}
// The words visible in the notice panels.
List<string> Labels() => Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( s => s.GetPanel() ).Where( p => p is not null ).SelectMany( p => p.Descendants )
	.Where( p => p.IsVisible && p.GetType().Name.Contains( "Notice" ) ).SelectMany( p => p.Descendants.OfType<Sandbox.UI.Label>() ).Where( l => l.IsVisible ).Select( l => l.Text ).ToList();
void Menu( string name, params object[] args ) => Named( "GameManager" ).GetMethod( name, bf ).Invoke( null, args );
Component Device( GameObject on ) => on.Components.GetAll().First( c => { for ( var t = c.GetType(); t is not null; t = t.BaseType ) if ( t.Name == "CircuitComponent" ) return true; return false; } );

try
{
	Component tool = null; System.Reflection.MethodInfo call = null;
	// Everything that takes a tool out comes before the count starts, so a refusal of the tool itself is not read as the action's.
	var needs = act switch { "remove" => "RemoverTool", "colour" => "ColourTool", "material" => "MaterialTool", "sign" => "SignTool", "surface" => "SurfaceTool",
		"stack" => "StackTool", "copy" or "paste" => "BlueprintTool", "wire" => "CircuitWireTool", "place-button" or "place-lamp" or "place-turret" => "CircuitSpawnTool", _ => null };
	if ( needs is not null ) { tool = await Tool( needs ); await Task.Delay( 900 ); }
	// "none" only looks: what the player was told in the last six seconds.
	if ( act != "none" ) foreach ( var card in Cards() ) queue.GetType().GetMethod( "Dismiss", bf ).Invoke( queue, new[] { Read( card, "Key" ) } );
	var before = (double)RealTime.Now - (act == "none" ? 6 : 0);
	// Watched while the action runs: a message can be gone again before the end.
	var shown = new Dictionary<int, int>(); var drawn = new HashSet<string>(); var watching = act != "none";
	async Task Watch()
	{
		while ( watching )
		{
			foreach ( var card in Cards() )
			{
				shown[(int)Read( card, "Id" )] = (int)Read( card, "Count" );
				var title = (string)Read( card, "Title" );
				if ( Labels().Contains( title ) ) drawn.Add( title );
			}
			await Task.Delay( 50 );
		}
	}
	var watch = Watch();
	switch ( act )
	{
		case "none": break;
		case "q-turret": Menu( "Spawn", Named( "GameManager" ).GetMethods( bf ).First( m => m.Name == "Spawn" ).GetParameters().Select( ( p, i ) => i == 0 ? "entity:turret/kestrel.sent" : p.HasDefaultValue ? p.DefaultValue : null ).ToArray() ); break;
		case "drive": me.GetType().GetMethod( "Drive", bf, null, new[] { typeof( GameObject ) }, null ).Invoke( me, new object[] { root } ); break;
		case "drive-stop": me.GetType().GetMethod( "StopDriving", bf ).Invoke( me, null ); break;
		case "carry": return "taken=" + me.GetComponent<PlayerCarry>().TryPickup( root.GetComponentInChildren<Rigidbody>() );
		case "carry-stop": Method( me.GetComponent<PlayerCarry>(), "Drop" ).Invoke( me.GetComponent<PlayerCarry>(), null ); break;
		case "delete": Menu( "DeleteInspectedObject", root ); break;
		case "break": Menu( "BreakInspectedProp", root.GetComponent<Prop>() ); break;
		case "ignite": Menu( "IgniteInspectedObject", root ); break;
		case "axis": Menu( "SetAxisLocks", root, true, true, true ); break;
		case "collisions": Menu( "SetCollisions", root, false, true ); break;
		case "breakable": Menu( "SetPropBreakable", root.GetComponentInChildren<Prop>( true ), root.GetComponentInChildren<Prop>( true ).Health <= 0 ); break;
		case "remove": Method( tool, "Remove" ).Invoke( tool, new object[] { root } ); break;
		case "colour": call = Method( tool, "SetColour" ); call.Invoke( tool, new object[] { root, Color.Red, Input( call, 2, "Primary" ) } ); break;
		case "material": call = Method( tool, "SetMaterial" ); call.Invoke( tool, new object[] { root, "materials/drn/door/flush_steel.vmat", Input( call, 2, "Primary" ) } ); break;
		case "surface":
			var settings = Method( tool, "Settings" ).Invoke( tool, null );
			Method( tool, "Apply" ).Invoke( tool, new object[] { root, (string)settings.GetType().GetMethod( "Write" ).Invoke( settings, null ), 0, "" } ); break;
		case "sign":
			var box = root.GetBounds();
			tool.GetType().GetMethods( bf ).First( m => m.Name == "Place" && m.GetParameters().Length == 5 )
				.Invoke( tool, new object[] { root, box.Center.WithZ( box.Maxs.z ), Vector3.Up, me.Controller.EyeAngles.Forward, (string)Read( tool, "Design" ) } ); break;
		case "stack":
			tool.GetType().GetMethods( bf ).First( m => m.Name == "Stack" && m.GetParameters().Length == 13 )
				.Invoke( tool, new object[] { root, 1, 0, 0, Vector3.Zero, Angles.Zero, false, true, 0, false, false, false, false } ); break;
		case "copy": call = Method( tool, "RequestCopy" ); call.Invoke( tool, new object[] { Point( call, root ), 0f, false, 0f, false } ); await Task.Delay( 3000 ); break;
		case "paste": call = Method( tool, "RequestPaste" ); call.Invoke( tool, new object[] { Point( call, null ), 0f, true, false, true } ); await Task.Delay( 3000 ); break;
		case "place-button": call = tool.GetType().GetMethods( bf ).First( m => m.Name == "Spawn" && m.GetParameters().Length == 5 );
			call.Invoke( tool, new object[] { Point( call, null, -25 ), "input.button", "", 0, null } ); break;
		case "place-lamp": call = tool.GetType().GetMethods( bf ).First( m => m.Name == "Spawn" && m.GetParameters().Length == 5 );
			call.Invoke( tool, new object[] { Point( call, null, 25 ), "display.lamp", "", 0, null } ); break;
		case "place-turret": call = tool.GetType().GetMethods( bf ).First( m => m.Name == "Spawn" && m.GetParameters().Length == 5 );
			call.Invoke( tool, new object[] { Point( call, null, 25 ), "kestrel.turret", "", 0, null } ); break;
		case "wire":
			tool.GetType().GetMethods( bf ).First( m => m.Name == "Link" && m.GetParameters().Length == 5 )
				.Invoke( tool, new object[] { Device( root ), "Out", Device( Find( "@ID2@" ) ), "A", 0 } ); break;
		case "spawner": Named( "Toolgun" ).GetMethod( "SetSpawner", bf ).Invoke( null, new object[] { "prop", "models/sbox/home/bentwood_chair/bentwood_chair.vmdl", null } ); break;
		default: return "unknown action";
	}
	await Task.Delay( act == "none" ? 100 : 2500 );
	watching = false; await watch;
	var told = System.Convert.ToDouble( refusals.GetProperty( "LastAt", bf ).GetValue( null ) ) > before ? refusals.GetProperty( "Last", bf ).GetValue( null ).ToString() : "nothing";
	// Our own cards, and whatever a tool put in a notice panel of its own.
	var words = Cards().Select( c => $"{Read( c, "Title" )} {Read( c, "Detail" )}".Trim() ).Concat( drawn ).Concat( Labels() ).Where( t => !string.IsNullOrWhiteSpace( t ) ).Distinct();
	return $"sent; told={told}; shown={shown.Values.Sum()}; drawn={drawn.Count}; reads={string.Join( " / ", words )}";
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
