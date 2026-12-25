// Tool actions build-act.cs does not have, sent the way the tool sends them: @ACT@ align | aim | surface | sign | handle | lock | wire, on
// @ID@ (wire: a button @ID@ to a light @ID2@; sign: with the words @ID2@). aim only takes out SurfaceTool and looks at the middle of the object.
var act = "@ACT@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
GameObject Find( string id ) => Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == id );
var me = Player.FindLocalPlayer(); var root = Find( "@ID@" ); if ( root is null ) return "ERR no such object";
var bag = me.GetComponent<PlayerInventory>();
async Task<Component> Tool( string name )
{
	bag.SwitchWeapon( bag.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 700 );
	var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
	gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { name } ); await Task.Delay( 1500 );
	return me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == name ) ?? throw new Exception( "no " + name );
}
System.Reflection.MethodInfo Method( Component on, string name )
{
	for ( var t = on.GetType(); t is not null; t = t.BaseType )
		if ( t.GetMethods( bf | System.Reflection.BindingFlags.DeclaredOnly ).FirstOrDefault( m => m.Name == name ) is { } m ) return m;
	throw new Exception( "no " + name );
}
object Input( System.Reflection.MethodInfo m, int at, string name ) => System.Enum.Parse( m.GetParameters()[at].ParameterType, name );
object Point( System.Reflection.MethodInfo m, GameObject on )
{
	var point = System.Activator.CreateInstance( m.GetParameters()[0].ParameterType );
	var at = on.GetBounds().Center;
	point.GetType().GetProperty( "GameObject" ).SetValue( point, on );
	point.GetType().GetProperty( "LocalTransform" ).SetValue( point, new Transform( on.WorldTransform.PointToLocal( at ), Rotation.Identity ) );
	return point;
}
try
{
	if ( act == "align" )
	{
		var tool = await Tool( "AlignTool" ); var call = Method( tool, "Apply" );
		call.Invoke( tool, new object[] { Point( call, root ), Input( call, 1, "NudgeMove" ), 0, 0, false, false, 0f, 8f, 0f, Vector3.Zero, Angles.Zero,
			Input( call, 11, "World" ), Input( call, 12, "Up" ), 16f, 15f } );
	}
	else if ( act == "wire" )
	{
		Component Device( GameObject on ) => on.Components.GetAll().First( c => { for ( var t = c.GetType(); t is not null; t = t.BaseType ) if ( t.Name == "CircuitComponent" ) return true; return false; } );
		var tool = await Tool( "CircuitWireTool" );
		tool.GetType().GetMethods( bf ).First( m => m.Name == "Link" && m.GetParameters().Length == 5 )
			.Invoke( tool, new object[] { Device( root ), "Out", Device( Find( "@ID2@" ) ), "On", 0 } );
	}
	else if ( act is "aim" or "surface" or "sign" )
	{
		var tool = await Tool( act == "sign" ? "SignTool" : "SurfaceTool" );
		me.Controller.EyeAngles = Rotation.LookAt( root.GetBounds().Center - me.EyeTransform.Position ).Angles(); await Task.Delay( 900 );
		var eye = me.EyeTransform;
		var hit = Game.ActiveScene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 400 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
		if ( hit.GameObject?.Root != root.Root ) return "ERR aims at " + (hit.GameObject?.Root.Name ?? "nothing");
		if ( act == "aim" ) return "aimed";
		if ( act == "surface" )
		{
			var settings = Method( tool, "Settings" ).Invoke( tool, null );
			settings.GetType().GetProperty( "Tint" ).SetValue( settings, Color.Red );
			Method( tool, "Apply" ).Invoke( tool, new object[] { root, (string)settings.GetType().GetMethod( "Write" ).Invoke( settings, null ), 0, "" } );
		}
		else
		{
			var design = (string)tool.GetType().GetProperty( "Design", bf ).GetValue( tool );
			if ( !design.Contains( "Hello" ) ) return "ERR the sign has no Hello to replace";
			tool.GetType().GetMethods( bf ).First( m => m.Name == "Place" && m.GetParameters().Length == 5 )
				.Invoke( tool, new object[] { root, hit.HitPosition, hit.Normal, me.Controller.EyeAngles.Forward, design.Replace( "Hello", "@ID2@" ) } );
		}
	}
	else if ( act is "handle" or "lock" )
	{
		var tool = await Tool( "CircuitDoorTool" ); var call = Method( tool, "Install" );
		call.Invoke( tool, new object[] { Point( call, root ), act == "lock" ? "key" : "handle", 0, 5, "" } );
	}
	else return "ERR unknown action";
	await Task.Delay( 2000 );
	var queue = System.AppDomain.CurrentDomain.GetAssemblies().Reverse().Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == "DrnNotify" ); } catch { return null; } } )
		.First( t => t is not null ).GetField( "Queue", bf ).GetValue( null );
	var cards = ((System.Collections.IEnumerable)queue.GetType().GetProperty( "Cards", bf ).GetValue( queue )).Cast<object>();
	return "sent; reads=" + string.Join( " / ", cards.Select( c => $"{c.GetType().GetProperty( "Title", bf )?.GetValue( c )} {c.GetType().GetProperty( "Detail", bf )?.GetValue( c )}".Trim() ) );
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
