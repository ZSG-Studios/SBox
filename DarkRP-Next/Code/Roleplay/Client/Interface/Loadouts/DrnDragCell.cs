using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// One drag-and-drop cell of the Inventory page: wraps a DrnItemTile, is a drop target, and when
/// <see cref="Draggable"/> is set starts the engine's mouse drag (the engine waits for real movement, so a click stays a click).
/// The page does everything else: ghost, target states and the server request.
/// </summary>
public sealed class DrnDragCell : Panel
{
	/// <summary>What this cell holds (and what a drop onto it means). Set by the page each render.</summary>
	public DrnInventoryPage.Cell Target { get; set; }
	public bool Draggable { get; set; }
	public Action<DrnDragCell> Started { get; set; }
	public Action<DrnDragCell> Moved { get; set; }
	public Action<DrnDragCell> Ended { get; set; }
	/// <summary>Cell width in UI units, set by the page from the width it measured; 0 leaves the width to flex (hotbar rows).
	/// The tile inside fills the cell (DrnInventoryPage.razor.scss), so no tile size is fixed here.</summary>
	public float Fit { get; set; }

	public DrnDragCell() => AddClass( "inv-cell" );

	public override void Tick()
	{
		base.Tick();
		Length? width = Fit > 0 ? Length.Pixels( Fit ) : null;
		if ( Style.Width != width ) Style.Width = width;
	}

	public override bool WantsDrag => Draggable && Target != null && Started != null;

	protected override void OnDragStart( DragEvent e )
	{
		base.OnDragStart( e );
		Started?.Invoke( this );
	}

	protected override void OnDrag( DragEvent e )
	{
		base.OnDrag( e );
		Moved?.Invoke( this );
	}

	protected override void OnDragEnd( DragEvent e )
	{
		base.OnDragEnd( e );
		Ended?.Invoke( this );
	}
}
