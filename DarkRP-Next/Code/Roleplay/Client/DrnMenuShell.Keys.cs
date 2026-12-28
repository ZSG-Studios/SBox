using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Arrow and page keys typed while the menu shows the cursor (CityKeyRelay). Inside the inventory,
// equipment and settings screens they move focus between that screen's controls instead of
// switching menu pages; elsewhere they keep the rail, page and scroll behaviour.
public partial class DrnMenuShell
{
	private bool ArrowTyped( string key ) => TypedArrow( key );

	private protected override bool TypedArrow( string key )
	{
		if ( !CanInteract() ) return false;
		var focus = InputFocus.Current;
		var scope = focus?.AncestorsAndSelf.FirstOrDefault( p => p is DrnInventoryPage or DrnSettings );
		if ( scope != null )
		{
			var step = key is "up" or "left" ? -1 : key is "down" or "right" ? 1 : 0;
			if ( step == 0 ) return false;
			StepFocus( scope, focus, step );
			// Never leave the screen from inside it; Escape and the rail do that.
			return true;
		}
		// Page keys switched old topic pages; the shell's pages scroll themselves.
		if ( key is "pageup" or "pagedown" ) return false;
		return base.TypedArrow( key );
	}

	private static bool StepFocus( Panel scope, Panel focus, int step )
	{
		var controls = scope.Descendants.Where( p => p.AcceptsFocus && p.IsVisible && !p.IsDeleting &&
			p.Box.Rect.Height > 0 && p is not TextEntry ).ToList();
		if ( controls.Count == 0 ) return false;
		var index = controls.IndexOf( focus );
		var next = controls[System.Math.Clamp( index < 0 ? 0 : index + step, 0, controls.Count - 1 )];
		if ( ReferenceEquals( next, focus ) || !next.Focus() ) return false;
		for ( var pane = next.Parent; pane != null && pane != scope.Parent; pane = pane.Parent ) pane.ScrollIntoView( next.Box.Rect );
		return true;
	}
}
