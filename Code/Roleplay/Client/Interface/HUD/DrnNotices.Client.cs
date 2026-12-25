#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Notices over an open menu. Menus reach every screen edge, so no corner is always free: the menu's own controls are
// measured and the cards go to the free spot nearest the bottom right corner (DrnNotifySpot).
public partial class DrnNotices
{
	private const float WideCard = 312f;   // $drn-hud-party
	private const float NarrowCard = 220f; // $drn-hud-card-narrow
	private const double ScanSeconds = 0.25;
	// Waiting for a place. Not 0: the engine lays out nothing inside a panel at 0, so its height would never be known.
	private const float Waiting = 0.01f;

	private readonly DrnNotifySpot spot = new();
	private DrnNotifySpot.Place place;
	private bool placed, narrow;
	private double nextScan;
	// The window size and scale the place was chosen in, and a nearer place with how many looks in a row it has been free.
	private Vector3 placedIn;
	private DrnNotifySpot.Place back;
	private int backLooks;
	private const int SteadyLooks = 3;

	partial void SpawnMenus( ref bool open ) =>
		open |= SpawnMenuHost.IsOpen || DrnPlayerHud.MenuCovers( Game.ActiveScene );

	partial void PlaceOverMenu()
	{
		if ( !overMenu || rows.Count == 0 )
		{
			// The next card over a menu starts unseen and shows once it has a place, so it never flashes over a button.
			float? rest = overMenu ? Waiting : null;
			if ( Style.Opacity != rest ) Style.Opacity = rest;
			if ( !placed ) return;
			placed = narrow = false;
			SetClass( "narrow", false );
			Style.Right = null;
			Style.Bottom = null;
			return;
		}
		// Another window size or interface scale: the old distances mean nothing there, so the cards wait unseen for a new place.
		var window = new Vector3( Parent.Box.Rect.Width, Parent.Box.Rect.Height, Parent.ScaleFromScreen * 1000f );
		if ( placed && placedIn != window )
		{
			placed = narrow = false;
			backLooks = 0;
			SetClass( "narrow", false );
			Style.Opacity = Waiting;
			nextScan = RealTime.NowDouble + ScanSeconds;
			return;
		}
		var now = RealTime.NowDouble;
		if ( now < nextScan && (placed || Style.Opacity == Waiting && placedIn != window) ) return;
		nextScan = now + ScanSeconds;

		var scale = Parent.ScaleFromScreen;
		var area = Parent.Box.Rect;
		var width = area.Width * scale;
		var height = area.Height * scale;
		var card = Box.Rect.Height * scale;
		// Not laid out yet.
		if ( !float.IsFinite( width ) || !float.IsFinite( height ) || width <= 0 || height <= 0 || !(card > 0) ) return;

		spot.Begin( width, height );
		ReadMenus( area, scale );
		var size = narrow ? NarrowCard : WideCard;
		var best = spot.Find( size, card );
		if ( !narrow && !best.Clear )
		{
			// A narrower card may fit beside the controls, in the Q menu's category column for one. Its words wrap more; the
			// real height is measured on the next look.
			var slim = spot.Find( NarrowCard, card * WideCard / NarrowCard );
			if ( slim.Beats( best ) )
			{
				narrow = true;
				placed = false;
				best = slim;
				size = NarrowCard;
				SetClass( "narrow", true );
			}
		}
		// Stay put unless somewhere else is clearly better, so the cards don't wander while a list scrolls.
		if ( placed )
		{
			var current = spot.At( place.Right, place.Bottom, size, card );
			if ( !best.Beats( current ) )
			{
				// Free here too, but a page still filling in, or another page, can leave the cards far from the corner. They go
				// back once the nearer place has stayed the same for a few looks.
				var same = best.Right == back.Right && best.Bottom == back.Bottom;
				backLooks = !best.Nearer( current ) ? 0 : same ? backLooks + 1 : 1;
				back = best;
				if ( backLooks < SteadyLooks ) return;
			}
		}
		backLooks = 0;
		placedIn = window;
		place = best;
		placed = true;
		Style.Right = Length.Pixels( place.Right );
		Style.Bottom = Length.Pixels( place.Bottom );
		Style.Opacity = null;
	}

	private void ReadMenus( Rect area, float scale )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() ) return;
		ReadMenu( CityOverlay.ActiveOverlay( scene )?.Panel, area, scale );
		ReadMenu( scene.Get<DrnScoreboard>()?.Panel, area, scale );
		if ( !SpawnMenuHost.IsOpen ) return;
		ReadMenu( scene.Get<SpawnMenuHost>()?.Panel, area, scale );
		// The C menu leaves the HUD on screen, so its cards are in the way too. The HUD piece is drawn by a transform: its own
		// Box.Rect is not where it is seen.
		if ( SpawnMenuHost.GetActiveMode() is not ContextMenuHost || scene.Get<HudLayer>()?.Canvas is not { } hud || !hud.IsValid() ) return;
		if ( DrnPlayerHud.CardDrawn( scene ) is { } piece ) Put( DrnNotifySpot.Mark.Fixed, piece, area, area, scale );
		// They stand on Sandbox's HUD layer, not on the bar's own screen. The pickups panel is the whole column: only its rows count.
		foreach ( var card in hud.Children )
		{
			if ( !card.IsVisible ) continue;
			if ( card is DrnAmmo ) Put( DrnNotifySpot.Mark.Fixed, card.Box.Rect, area, area, scale );
			else if ( card is DrnPickups )
				foreach ( var row in card.Descendants )
					if ( row.HasClass( "pickup" ) ) Put( DrnNotifySpot.Mark.Fixed, row.Box.Rect, area, area, scale );
		}
	}

	private void ReadMenu( Panel menu, Rect area, float scale )
	{
		if ( !menu.IsValid() || menu.IsDeleting || !menu.IsVisible ) return;
		Read( menu, area, area, scale, false );
		// Open drop-downs and row menus hang on the screen's popup layer, not inside the menu.
		if ( menu.FindPopupPanel() is not { } layer || !layer.IsValid() ) return;
		foreach ( var child in layer.Children )
			if ( child is BasePopup or DrnOverlayHost && !child.IsDeleting && child.IsVisible ) Read( child, area, area, scale, false );
	}

	private void Read( Panel parent, Rect clip, Rect area, float scale, bool scrolling )
	{
		foreach ( var child in parent.Children )
		{
			if ( !child.IsValid() || child.IsDeleting || !child.IsVisible || child.ComputedStyle is not { } style ) continue;
			var rect = child.Box.Rect;
			// A backdrop that closes the menu is clickable too, but it is not something to keep clear of.
			if ( IsControl( child, style.Cursor ) && rect.Width * rect.Height < area.Width * area.Height * 0.3f )
			{
				Put( scrolling ? DrnNotifySpot.Mark.Scrolling : DrnNotifySpot.Mark.Fixed, rect, clip, area, scale );
				continue;
			}
			if ( child is Label ) Put( DrnNotifySpot.Mark.Text, rect, clip, area, scale );
			if ( !child.HasChildren ) continue;
			var inner = clip;
			var scrolls = scrolling;
			if ( style.OverflowY is not (null or OverflowMode.Visible) )
			{
				inner = Overlap( clip, rect );
				if ( inner.Width <= 0 || inner.Height <= 0 ) continue;
				scrolls |= child.HasScrollY && child.ScrollSize.y > 1;
			}
			Read( child, inner, area, scale, scrolls );
		}
	}

	// Disabled buttons count: they come back while the card is up.
	private static bool IsControl( Panel panel, string cursor ) =>
		cursor == "pointer" || panel is Button or TextEntry or SliderControl ||
		panel.HasClass( "drn-btn" ) || panel.HasClass( "drn-search" ) || panel.HasClass( "drn-field-box" );

	private static Rect Overlap( Rect a, Rect b )
	{
		var left = MathF.Max( a.Left, b.Left );
		var top = MathF.Max( a.Top, b.Top );
		return new Rect( left, top, MathF.Max( 0, MathF.Min( a.Right, b.Right ) - left ), MathF.Max( 0, MathF.Min( a.Bottom, b.Bottom ) - top ) );
	}

	private void Put( DrnNotifySpot.Mark mark, Rect rect, Rect clip, Rect area, float scale )
	{
		var seen = Overlap( rect, clip );
		if ( seen.Width <= 0 || seen.Height <= 0 ) return;
		spot.Add( mark, (seen.Left - area.Left) * scale, (seen.Top - area.Top) * scale, (seen.Right - area.Left) * scale, (seen.Bottom - area.Top) * scale );
	}
}
#endif
