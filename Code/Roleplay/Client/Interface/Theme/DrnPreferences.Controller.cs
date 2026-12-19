using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnPreferences
{
	private const int Columns = 5;
	private readonly Panel[] swatchButtons = new Panel[8 * Columns];
	private Panel fieldScroll { get; set; }
	private Panel cancelControl { get; set; }
	private ulong? padFrame;
	private ulong? backFrame;

	private bool wasUsingPad;

	private void BindController()
	{
		padBack ??= LeaveControllerEdit;
		padBusy ??= () => padFrame == Application.FrameCount || backFrame == Application.FrameCount;
		usingPad ??= () => Input.UsingController;

		var returning = wasUsingPad && !Input.UsingController;
		wasUsingPad = Input.UsingController;
		manualReturn = null;
		if ( !returning || InputFocus.Next != null || FirstInvalid() < 0 ) return;
		var source = InputFocus.Current;
		if ( !Owned( source ) || Array.IndexOf( swatchButtons, source ) < 0 ) return;
		var epoch = generation;
		var version = edits;
		// Resolve the field after keyed entries have been rebound. A newer focus wins.
		manualReturn = () =>
		{
			if ( Input.UsingController || InputFocus.Next != null || InputFocus.Current != source ||
				!Owned( source ) || !Owned( fieldScroll ) || !CanChange( epoch, version ) ) return;
			var slot = FirstInvalid();
			if ( slot < 0 || !Owned( hexEntries[slot] ) ) return;
			var entry = hexEntries[slot];
			if ( entry.Focus() ) fieldScroll.ScrollIntoView( entry.Box.Rect );
		};
	}

	private bool Owned( Panel control ) => control.IsValid() && !control.IsDeleting &&
		control.AncestorsAndSelf.Contains( this );

	// The M menu routes Reload to Cancel outside text fields. During teardown it
	// clears Finished first, so the unconditional discard path remains available.
	internal bool LeaveControllerEdit()
	{
		if ( backFrame == Application.FrameCount ) return true;
		if ( !Input.UsingController || !Input.Pressed( "Reload" ) ) return false;
		if ( SessionRetired || !this.IsValid() || IsDeleting || !IsVisible || Finished == null ||
			CanApply == null || InputFocus.Next != null ) return true;
		var current = InputFocus.Current;
		if ( current != null && !Owned( current ) ) return Draft() != DrnTheme.Current;
		var editing = current != null && (Array.IndexOf( swatchButtons, current ) >= 0 ||
			(current is TextEntry hex && Array.IndexOf( hexEntries, hex ) >= 0));
		if ( current is TextEntry && !editing ) return true;
		var dirty = Draft() != DrnTheme.Current;
		if ( !editing && !dirty ) return false;

		backFrame = Application.FrameCount;
		focusReturn = null;
		generation++;
		if ( editing ) current.Blur();
		if ( dirty && Owned( cancelControl ) ) cancelControl.Focus();
		return true;
	}

	internal void NavigateSwatches( int step, bool use )
	{
		var frame = Application.FrameCount;
		if ( padFrame == frame || backFrame == frame || InputFocus.Next != null ||
			!CanChange( generation, edits ) || !Owned( fieldScroll ) ) return;

		var current = InputFocus.Current;
		var index = current == null ? -1 : Array.IndexOf( swatchButtons, current );
		var field = current is TextEntry hex ? Array.IndexOf( hexEntries, hex ) : -1;
		if ( current is TextEntry && field < 0 ) return;
		if ( step != 0 )
		{
			padFrame = frame;
			focusReturn = null;
			edits++;
			// Leaving a hex entry moves focus only. Its partial text remains in fields.
			if ( field >= 0 )
			{
				generation++;
				index = field * Columns + (step > 0 ? -1 : Columns);
			}
			else if ( index < 0 ) index = step > 0 ? -1 : 0;
			var target = swatchButtons[(index + step + swatchButtons.Length) % swatchButtons.Length];
			if ( Owned( target ) && target.Focus() ) fieldScroll.ScrollIntoView( target.Box.Rect );
			return;
		}

		if ( !use || !Owned( current ) ) return;
		if ( current == cancelControl )
		{
			CancelButton( generation, edits );
			padFrame = frame;
			return;
		}
		if ( index < 0 ) return;
		var slot = index / Columns;
		Pick( generation, edits, slot, Swatches( slot )[index % Columns], Game.Language?.SelectedCode );
		padFrame = frame;
		// The pad stays on the choice. Only mouse and keyboard picks request the hex caret.
		focusReturn = null;
	}
}

#if !SERVER
// Route configured actions before CityOverlay suppresses gameplay input.
internal sealed partial class DrnPalettePad : GameObjectSystem
{
	private readonly Game.Overlay overlay = new();

	public DrnPalettePad( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		Listen( Stage.StartUpdate, -2, Navigate, "DarkRP Next palette navigation" );
	}

	private static DrnPreferences Find( Panel panel )
	{
		if ( !panel.IsValid() || panel.IsDeleting || !panel.IsVisible ) return null;
		if ( panel is DrnPreferences editor )
			return editor.Finished != null && !editor.SessionRetired ? editor : null;
		foreach ( var child in panel.Children )
			if ( Find( child ) is { } match ) return match;
		return null;
	}

	private void Navigate()
	{
		if ( !Input.UsingController || !DarkRPNext.DrnFocus.Has || overlay.IsOpen || Scene != Game.ActiveScene ||
			Input.EscapePressed || Input.Pressed( "Chat" ) || DrnControls.AnyPressed() || InputFocus.Next != null ) return;
		var back = Input.Pressed( "Reload" );
		var next = Input.Pressed( "SlotNext" );
		var previous = Input.Pressed( "SlotPrev" );
		var use = Input.Pressed( "Use" );
		if ( !back && !next && !previous && !use ) return;
		if ( DrnMenu.OpenPanel( Scene ) is not { } menuPanel ||
			Find( menuPanel ) is not { } editor ) return;
		// Back outside a field belongs to the M menu, which calls the editor's Cancel.
		if ( back )
		{
			if ( InputFocus.Current is TextEntry ) editor.LeaveControllerEdit();
		}
		else if ( !next || !previous ) editor.NavigateSwatches( next ? 1 : previous ? -1 : 0, use );
	}
}
#endif
