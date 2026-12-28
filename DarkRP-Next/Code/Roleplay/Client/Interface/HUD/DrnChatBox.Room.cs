#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The chat stays below the HUD's left column (objective and party cards): its history gives up height, and where not
// even two short messages would fit, the column steps aside until the box closes.
public partial class DrnChatBox
{
	// Set by the mount. The column is on another layer, so only screen pixels compare.
	internal Panel Column { get; set; }

	private const float ColumnGap = 10f;                     // $drn-hud-pad
	private const float FewestLines = 72f;
	private const float OpenLines = 220f, ClosedLines = 320f; // twins: $drn-hud-chat-open, $drn-hud-chat-height

	partial void KeepBelowColumn()
	{
		if ( !history.IsValid() || history.Parent is not { } box ) return;
		var lowest = 0f;
		if ( Column.IsValid() )
		{
			foreach ( var card in Column.Children )
				if ( card.IsValid() && card.IsVisible && card.Box.Rect.Height > 0 ) lowest = MathF.Max( lowest, card.Box.Rect.Bottom );
			lowest = MathF.Min( lowest, Column.Box.Rect.Bottom ); // the column cuts what is past its own limit
		}

		var most = open ? OpenLines : ClosedLines;
		var room = most;
		if ( lowest > 0 && box.Box.Rect.Height > 0 )
		{
			var chrome = box.Box.Rect.Height - history.Box.Rect.Height;
			room = (box.Box.Rect.Bottom - lowest - chrome) * ScaleFromScreen - ColumnGap;
		}

		var crowded = open && room < FewestLines;
		if ( Column.IsValid() ) Column.SetClass( "chatting", crowded );
		var limit = !crowded && room < most ? MathF.Max( room, FewestLines ) : most;
		limit = WholeRows( limit );
		history.Style.MaxHeight = limit < most ? Length.Pixels( MathF.Ceiling( limit ) ) : null;
	}

	// Where the messages do not all fit, the history is exactly as high as the newest whole ones, so no half message
	// is left out at the top and no hole opens under the title. One row taller than the room keeps the room.
	private float WholeRows( float room )
	{
		Panel last = null;
		var whole = 0f;
		var cut = false;
		var rows = history.Children.ToList();
		for ( var i = rows.Count - 1; i >= 0; i-- )
		{
			var row = rows[i];
			if ( !row.IsValid() || row.Box.Rect.Height <= 0 ) continue;
			last ??= row;
			var span = (last.Box.Rect.Bottom - row.Box.Rect.Top) * ScaleFromScreen;
			if ( span > room + 0.5f ) { cut = true; break; }
			whole = span;
		}
		return cut && whole > 0 ? whole : room;
	}

	public override void OnDeleted()
	{
		if ( Column.IsValid() ) Column.SetClass( "chatting", false );
		base.OnDeleted();
	}
}
#endif
