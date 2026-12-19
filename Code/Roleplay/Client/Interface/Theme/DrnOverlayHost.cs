using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// A full-screen layer over the panel that opened it, for Theme's floating pieces (DrnMenuPopup, DrnConfirm). It sits
/// in the source's popup layer (its UI root), so a scrolling list or a card can't clip it, and it carries the
/// theme itself (no Sandbox popup styling). It closes when the player clicks outside its content, presses Escape, or
/// the source panel goes away or is hidden (the M menu closing). Only one is open per root at a time.
/// </summary>
public abstract class DrnOverlayHost : DrnThemedPanel
{
	/// <summary>The panel that opened this overlay.</summary>
	public Panel Source { get; private set; }
	/// <summary>Called once when the overlay closes, however it closed.</summary>
	public Action Closed { get; set; }

	private bool closing;

	protected DrnOverlayHost() => AddClass( "drn-overlay-host" );

	/// <summary>Places this overlay over <paramref name="source"/>'s root, closing any other Theme overlay there.</summary>
	protected bool Attach( Panel source )
	{
		if ( source == null || !source.IsValid() ) return false;
		var layer = source.FindPopupPanel() ?? source.FindRootPanel();
		if ( layer == null || !layer.IsValid() ) return false;
		foreach ( var child in layer.Children )
			if ( child is DrnOverlayHost other && other != this ) other.Close();
		Source = source;
		Parent = layer;
		return true;
	}

	public void Close()
	{
		if ( closing ) return;
		closing = true;
		Closed?.Invoke();
		Delete();
	}

	public override void Tick()
	{
		base.Tick();
		if ( closing ) return;
		if ( Source == null || !Source.IsValid() || Source.IsDeleting || !Source.IsVisible )
		{
			Close();
			return;
		}
		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			Close();
		}
	}

	protected override void OnClick( MousePanelEvent e )
	{
		base.OnClick( e );
		// A click on the layer itself (not on the menu or dialog inside it) dismisses.
		if ( e.Target == this ) Close();
	}

	/// <summary>
	/// Pad and keyboard navigation over <paramref name="items"/> (the enabled rows or buttons, in order): SlotNext / Down
	/// and SlotPrev / Up move the highlight, Use / Enter picks it, Reload (pad Back) closes. The keys this handles
	/// are cleared, so the M menu behind doesn't also change page. Call from Tick. Returns the highlighted index.
	/// </summary>
	protected int Navigate( System.Collections.Generic.IReadOnlyList<Panel> items, int index, Action<Panel> pick )
	{
		if ( items == null || items.Count == 0 ) return -1;
		var pad = Input.UsingController;
		var next = (pad && Input.Pressed( "SlotNext" )) || Input.Keyboard.Pressed( "DOWNARROW" );
		var previous = (pad && Input.Pressed( "SlotPrev" )) || Input.Keyboard.Pressed( "UPARROW" );
		var choose = (pad && Input.Pressed( "Use" )) || Input.Keyboard.Pressed( "ENTER" );
		var back = pad && Input.Pressed( "Reload" );
		if ( pad ) { Input.Clear( "SlotNext" ); Input.Clear( "SlotPrev" ); Input.Clear( "Use" ); Input.Clear( "Reload" ); }
		if ( back ) { Close(); return -1; }
		if ( next ) index = index < 0 ? 0 : (index + 1) % items.Count;
		else if ( previous ) index = index <= 0 ? items.Count - 1 : index - 1;
		index = Math.Clamp( index, -1, items.Count - 1 );
		for ( var i = 0; i < items.Count; i++ ) items[i]?.SetClass( "highlight", i == index );
		if ( (next || previous) && index >= 0 ) items[index].Focus();
		if ( choose && index >= 0 ) pick?.Invoke( items[index] );
		return index;
	}

	/// <summary>A Label child with Theme classes (no tokenising), for overlays built in code.</summary>
	internal static Label AddText( Panel parent, string text, string classes )
	{
		var label = parent.AddChild<Label>( classes );
		label.Tokenize = false;
		label.Text = text ?? "";
		return label;
	}

	/// <summary>An IconPanel child with Theme classes.</summary>
	internal static IconPanel AddIcon( Panel parent, string icon, string classes )
	{
		var glyph = parent.AddChild<IconPanel>( classes );
		glyph.Text = icon ?? "";
		return glyph;
	}

	/// <summary>Screen pixels to this layer's own layout units.</summary>
	protected Vector2 ToLocal( Vector2 screen )
	{
		var scale = ScaleToScreen > 0f ? ScaleToScreen : 1f;
		return (screen - Box.Rect.Position) / scale;
	}

	/// <summary>Screen size of the layer in its own layout units.</summary>
	protected Vector2 LocalSize
	{
		get
		{
			var scale = ScaleToScreen > 0f ? ScaleToScreen : 1f;
			return Box.Rect.Size / scale;
		}
	}
}
