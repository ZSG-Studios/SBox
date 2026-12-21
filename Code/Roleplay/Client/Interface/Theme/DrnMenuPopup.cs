using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// A floating list of choices: DrnSelect's drop-down and the right-click context menu.
/// <code>
/// var menu = DrnMenuPopup.Open( button );                // below the button, at least as wide
/// var menu = DrnMenuPopup.OpenAtMouse( row );            // context menu at the pointer
/// menu.AddItem( "Rename", "edit", Rename );
/// menu.AddDivider();
/// menu.AddItem( "Delete", "delete", Delete, danger: true );
/// </code>
/// Every row is the same height; the chosen one shows a check at the right (reserved on every row, so nothing moves).
/// Picking a row closes the menu first, then runs its action. It flips above the source or left of the pointer
/// when there's no room, and closes on a click outside, Escape, or when its source goes away.
/// </summary>
public sealed class DrnMenuPopup : DrnOverlayHost
{
	private readonly Panel box;
	private Vector2? at;
	private bool matchWidth;
	private readonly System.Collections.Generic.List<Panel> rows = new();
	private readonly System.Collections.Generic.Dictionary<Panel, Action> actions = new();
	private int highlighted = -1;

	private DrnMenuPopup()
	{
		box = Add.Panel( "drn-menu" );
	}

	/// <summary>Below <paramref name="source"/> (above when there's no room), at least as wide as it.</summary>
	public static DrnMenuPopup Open( Panel source )
	{
		var menu = new DrnMenuPopup { matchWidth = true };
		if ( !menu.Attach( source ) ) { menu.Delete(); return null; }
		return menu;
	}

	/// <summary>At the pointer, for right-click menus on rows and tiles.</summary>
	public static DrnMenuPopup OpenAtMouse( Panel source )
	{
		var menu = new DrnMenuPopup();
		if ( !menu.Attach( source ) ) { menu.Delete(); return null; }
		menu.at = Mouse.Position;
		return menu;
	}

	/// <summary>Right-clicking <paramref name="target"/> opens a context menu at the pointer, filled by <paramref name="build"/>. Call once.</summary>
	public static void OnRightClick( Panel target, Action<DrnMenuPopup> build )
	{
		if ( target == null || build == null ) return;
		target.AddEventListener( "onrightclick", () =>
		{
			if ( OpenAtMouse( target ) is { } menu ) build( menu );
		} );
	}

	/// <summary>One choice. <paramref name="selected"/> shows the check; <paramref name="danger"/> colours it as destructive.</summary>
	public Panel AddItem( string text, string icon, Action pressed, bool selected = false, bool disabled = false, bool danger = false )
	{
		var row = box.Add.Panel( "drn-menu-item" );
		row.SetClass( "selected", selected );
		row.SetClass( "disabled", disabled );
		row.SetClass( "danger", danger );
		var glyph = AddIcon( row, icon, "drn-icon drn-menu-icon" );
		glyph.SetClass( "empty", string.IsNullOrEmpty( icon ) );
		AddText( row, text, "drn-label drn-menu-text" );
		AddIcon( row, selected ? "check" : "", "drn-icon drn-menu-mark" );
		row.AcceptsFocus = !disabled;
		if ( !disabled )
		{
			void Run() { if ( !CurrentDialog ) return; Close(); pressed?.Invoke(); }
			rows.Add( row );
			actions[row] = Run;
			// A pad opens on the chosen option.
			if ( selected && Input.UsingController ) highlighted = rows.Count - 1;
			row.AddEventListener( "onclick", Run );
		}
		return row;
	}

	/// <summary>A thin line between groups of choices.</summary>
	public void AddDivider() => box.Add.Panel( "drn-divider drn-menu-divider" );

	/// <summary>A small muted heading over a group (e.g. the player's name over their actions).</summary>
	public void AddHeading( string text )
	{
		AddText( box, text, "drn-caption drn-menu-heading" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !this.IsValid() || IsDeleting || Source == null || !Source.IsValid() ) return;
		Place();
		highlighted = Navigate( rows, highlighted, row => { if ( actions.TryGetValue( row, out var run ) ) run(); } );
	}

	// Positioned every frame from the source's current box, so it follows scrolling and interface scale.
	private void Place()
	{
		var size = LocalSize;
		var menu = box.Box.Rect.Size / (ScaleToScreen > 0f ? ScaleToScreen : 1f);
		Vector2 pos;
		if ( at is { } pointer )
		{
			pos = ToLocal( pointer );
			if ( pos.x + menu.x > size.x ) pos.x -= menu.x;
			if ( pos.y + menu.y > size.y ) pos.y -= menu.y;
		}
		else
		{
			var source = Source.Box.Rect;
			var topLeft = ToLocal( source.Position );
			var bottomRight = ToLocal( source.Position + source.Size );
			var width = bottomRight.x - topLeft.x;
			if ( matchWidth ) box.Style.MinWidth = Length.Pixels( width );
			pos = new Vector2( topLeft.x, bottomRight.y + DrnMenuGap );
			if ( pos.y + menu.y > size.y && topLeft.y - menu.y - DrnMenuGap >= 0 ) pos.y = topLeft.y - menu.y - DrnMenuGap;
			if ( pos.x + menu.x > size.x ) pos.x = bottomRight.x - menu.x;
		}
		box.Style.Left = Length.Pixels( MathF.Max( 0f, pos.x ) );
		box.Style.Top = Length.Pixels( MathF.Max( 0f, pos.y ) );
		// Hidden for the first frame, before the menu has a size to place.
		box.Style.Opacity = menu.x > 0f ? 1f : 0f;
	}

	/// <summary>Gap between the source and the menu, in layout units ($drn-space-xs).</summary>
	private const float DrnMenuGap = 5f;
}
