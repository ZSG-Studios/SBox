// Method body for the engine's run_csharp tool: presses keys and uses the mouse from inside the game, with no OS input and no
// window focus. It calls the engine's own input router, where SDL delivers real events, so everything after SDL is the real path.
// __LINES__ holds the steps; each answers one line.
//   focus              hidden test CLIENTS only: tell the engine its window has focus (never needed in the editor dev session)
//   blur               undo focus, as a player alt-tabbing away
//   tap:tab  down:alt  up:alt  chord:alt+1        key names are the engine's (tab, escape, enter, m, q, 1, alt, shift, f4)
//   text:hello         typing into the focused text box
//   wheel:-1           one notch down at the current cursor (1 is up)
//   mouse:MouseLeft    press and release a button where the cursor is (world actions; MouseRight, MouseMiddle)
//   click:SEL  rclick:SEL  hover:SEL              SEL is any of type=Name class=name in=ancestorClass nth=2 text=Words, space separated
//   drag:SEL>SEL       press on the first, move in steps, release on the second
//   find:SEL           how many visible panels match, with their centres and text
//   held:tab           what the game reads for that key this frame
var lines = new string[] { __LINES__ };
var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
var engine = AppDomain.CurrentDomain.GetAssemblies().First( a => a.GetName().Name == "Sandbox.Engine" );
var router = engine.GetType( "Sandbox.Engine.InputRouter", true );
var window = engine.GetType( "Sandbox.Engine.WindowInput", true );
// The key-name table lives in Sandbox.UI.dll, under the engine namespace.
var ui = typeof( Sandbox.UI.Panel ).Assembly;
var translate = ui.GetType( "Sandbox.Engine.KeyTranslation", true ).GetMethod( "StringToButtonCode", flags );
var buttonCode = translate.ReturnType;

object Code( string name )
{
	var code = translate.Invoke( null, new object[] { name } );
	if ( System.Convert.ToInt32( code ) <= 0 ) throw new Exception( $"unknown key {name}" );
	return code;
}
void Route( string method, params object[] args ) => router.GetMethod( method, flags ).Invoke( null, args );
async Task Frames() => await Task.Delay( 120 );
async Task Key( string name, bool down ) { var code = Code( name ); Route( "OnKey", code, code, down, false ); await Frames(); }

IEnumerable<Sandbox.UI.Panel> Panels() => Game.ActiveScene.GetAllComponents<ScreenPanel>()
	.Select( s => s.GetPanel() ).Where( p => p is not null ).SelectMany( p => p.Descendants );
// World panels (nameplates) are for find only: their boxes are not screen positions, so Centre never takes one.
IEnumerable<Sandbox.UI.Panel> World() => Game.ActiveScene.GetAllComponents<PanelComponent>()
	.Where( c => c.Components.Get<WorldPanel>() is not null && c.Panel is not null ).SelectMany( c => c.Panel.Descendants );
string Text( Sandbox.UI.Panel p ) => p is Sandbox.UI.Label l ? l.Text ?? "" : string.Join( " ", p.Descendants.OfType<Sandbox.UI.Label>().Select( l2 => l2.Text ) );
bool Inside( Sandbox.UI.Panel p, string css ) { for ( var at = p.Parent; at is not null; at = at.Parent ) if ( at.HasClass( css ) ) return true; return false; }
List<Sandbox.UI.Panel> Match( string selector, bool world = false )
{
	string type = null, css = null, under = null, words = null; var nth = 0;
	// text= takes the rest of the selector, so it may hold spaces; put it last.
	var at = selector.IndexOf( "text=" );
	if ( at >= 0 ) { words = selector[(at + 5)..].Trim(); selector = selector[..at]; }
	foreach ( var part in selector.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
	{
		if ( part.StartsWith( "type=" ) ) type = part[5..];
		else if ( part.StartsWith( "class=" ) ) css = part[6..];
		else if ( part.StartsWith( "in=" ) ) under = part[3..];
		else if ( part.StartsWith( "nth=" ) ) nth = int.Parse( part[4..] );
	}
	var found = (world ? Panels().Concat( World() ) : Panels()).Where( p => p.IsVisible && p.Box.Rect.Width > 0 && (type is null || p.GetType().Name == type) && (css is null || p.HasClass( css )) && (under is null || Inside( p, under )) ).ToList();
	if ( words is not null )
	{
		var exact = found.Where( p => Text( p ).Trim().Equals( words, StringComparison.OrdinalIgnoreCase ) ).ToList();
		found = exact.Count > 0 ? exact : found.Where( p => Text( p ).Contains( words, StringComparison.OrdinalIgnoreCase ) ).ToList();
		// The innermost match: a label rather than the page that contains it.
		if ( type is null && css is null ) found = found.Where( p => !found.Any( o => o != p && o.Parent == p ) ).ToList();
	}
	return nth > 0 ? found.Skip( nth - 1 ).Take( 1 ).ToList() : found;
}
Vector2 Centre( string selector )
{
	var found = Match( selector );
	if ( found.Count == 0 ) throw new Exception( $"nothing visible matches {selector}" );
	return found[0].Box.Rect.Center;
}
var cursor = Mouse.Position;
async Task Move( Vector2 to )
{
	Route( "OnMousePositionChange", to.x, to.y, to.x - cursor.x, to.y - cursor.y );
	cursor = to; await Frames();
}
async Task Button( string name, bool down ) { Route( "OnMouseButton", Enum.Parse( buttonCode, name ), down, 1 ); await Frames(); }

var results = new List<string>();
foreach ( var line in lines )
{
	try
	{
		var colon = line.IndexOf( ':' );
		var verb = colon < 0 ? line : line[..colon];
		var arg = colon < 0 ? "" : line[(colon + 1)..];
		switch ( verb )
		{
			case "focus" or "blur":
				if ( Application.IsEditor ) throw new Exception( "not in the editor: rp_dev_session 1 already stands in for focus" );
				// initialized = false stops the engine recomputing focus from a window that does not have it, and stops
				// it ever capturing or moving a cursor.
				window.GetField( "initialized", flags ).SetValue( null, false );
				window.GetField( "focused", flags ).SetValue( null, verb == "focus" );
				if ( verb == "blur" ) Route( "OnWindowActive", false );
				await Frames(); results.Add( $"focused={Application.IsFocused}" ); break;
			case "tap": await Key( arg, true ); await Key( arg, false ); results.Add( $"tapped {arg}" ); break;
			case "down": await Key( arg, true ); results.Add( $"down {arg}" ); break;
			case "up": await Key( arg, false ); results.Add( $"up {arg}" ); break;
			case "chord":
				var keys = arg.Split( '+' );
				foreach ( var k in keys ) await Key( k, true );
				foreach ( var k in keys.Reverse() ) await Key( k, false );
				results.Add( $"chord {arg}" ); break;
			case "mouse": await Button( arg, true ); await Button( arg, false ); results.Add( $"pressed {arg}" ); break;
			// A mouse button kept down or let go, for steps that need it held: a grab, or a wheel chosen on release.
			case "hold": await Button( arg, true ); results.Add( $"holding {arg}" ); break;
			case "release": await Button( arg, false ); results.Add( $"released {arg}" ); break;
			case "text": Route( "OnText", arg ); await Frames(); results.Add( $"typed {arg.Length} characters" ); break;
			case "wheel":
				var notch = int.Parse( arg );
				Route( "OnMouseWheel", 0f, (float)notch, 0, notch ); await Frames(); results.Add( $"wheel {notch}" ); break;
			case "hover": await Move( Centre( arg ) ); results.Add( $"over {cursor.x:0},{cursor.y:0}" ); break;
			case "click" or "rclick":
				var button = verb == "click" ? "MouseLeft" : "MouseRight";
				await Move( Centre( arg ) ); await Button( button, true ); await Button( button, false );
				await Task.Delay( 300 ); results.Add( $"{verb} {cursor.x:0},{cursor.y:0}" ); break;
			case "drag":
				var ends = arg.Split( '>' );
				var from = Centre( ends[0] );
				await Move( from ); await Button( "MouseLeft", true );
				var to = Centre( ends[1] );
				for ( var i = 1; i <= 6; i++ ) await Move( Vector2.Lerp( from, to, i / 6f ) );
				await Button( "MouseLeft", false ); await Task.Delay( 500 );
				results.Add( $"dragged {from.x:0},{from.y:0} to {to.x:0},{to.y:0}" ); break;
			case "find":
				var hits = Match( arg, true );
				results.Add( $"{hits.Count}: " + string.Join( " | ", hits.Take( 12 ).Select( p => $"{p.GetType().Name}@{p.Box.Rect.Center.x:0},{p.Box.Rect.Center.y:0} '{Text( p )}'" ) ) ); break;
			// Every panel of a type, shown or not, and what hides it: its own size and classes, then each hidden ancestor.
			case "why":
				var every = Panels().Concat( Game.ActiveScene.GetAllComponents<PanelComponent>().Select( c => c.Panel )
						.Where( p => p is not null ).SelectMany( p => p.Descendants ) ).Distinct().Where( p => p.GetType().Name == arg ).ToList();
				// GamePreferences is internal to the game, so it is read through the found panel's assembly.
				var drawHud = every.FirstOrDefault()?.GetType().Assembly.GetTypes().FirstOrDefault( t => t.Name == "GamePreferences" )?.GetProperty( "DrawHud" )?.GetValue( null );
				results.Add( $"{arg} {every.Count} drawHud={drawHud} " + string.Join( " | ", every.Select( p =>
				{
					var hidden = new List<string>();
					for ( var at = p; at is not null; at = at.Parent )
						if ( !at.IsVisibleSelf ) hidden.Add( $"{at.GetType().Name}.{string.Join( '.', at.Class )}" );
					return $"visible={p.IsVisible} size={p.Box.Rect.Width:0}x{p.Box.Rect.Height:0} class={string.Join( '.', p.Class )} children={p.ChildrenCount} hiddenBy={string.Join( '<', hidden )}";
				} ) ) ); break;
			case "held": results.Add( $"{arg} down={Input.Keyboard.Down( arg )}" ); break;
			default: throw new Exception( $"unknown step {verb}" );
		}
	}
	catch ( Exception e )
	{
		var inner = e is System.Reflection.TargetInvocationException { InnerException: { } i } ? i : e;
		results.Add( "ERR: " + inner.Message );
	}
}
return string.Join( "\n", results.Select( r => r.Replace( "\r", "" ).Replace( "\n", " " ) ) );
