using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Keyboard navigation on the F4 Home page.</summary>
public partial class DrnMenuShell
{
	// On Home, Up and Down move focus through the rail and the Home cards (the same order as the controller),
	// and Enter or Space activates the focused entry. Anywhere else, the arrows scroll as before.
	private protected override void MoveVertical( int direction )
	{
		var current = InputFocus.Current;
		if ( !atHome || editingColors != null || current is TextEntry || InputFocus.Next != null ||
			visit?.IsCurrent( Scene ) != true || !CanNavigate( visit ) )
		{
			base.MoveVertical( direction );
			return;
		}

		var position = current == null ? -1 : PadPosition( current );
		// Focus inside another control on Home (for example First steps) keeps the scroll behaviour.
		if ( current != null && position < 0 )
		{
			base.MoveVertical( direction );
			return;
		}

		var count = HomePadOrder.Length;
		if ( position < 0 ) position = direction > 0 ? -1 : 0;
		for ( var i = 0; i < count; i++ )
		{
			position = (position + count + direction) % count;
			if ( FocusHomeCard( HomePadOrder[position] ) ) return;
		}
	}

	// Same as GuideShortcut.CityPressed, which is client-only. DrnControls.Pressed is false on the server.
	private static bool CityKeyPressed => !DrnKeyCapture.HoldsKeys && (DrnControls.Pressed( DrnControl.City ) || DrnControls.Pressed( DrnControl.CityAlternate ));

	private int PadPosition( Panel focus ) => focus == null ? -1 : Array.FindIndex( HomePadOrder, card => PadControl( card ) == focus );
}
