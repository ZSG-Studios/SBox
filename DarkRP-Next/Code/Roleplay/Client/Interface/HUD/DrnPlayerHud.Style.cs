#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
	private const string HudSheet = "/Roleplay/Client/Interface/HUD/DrnPlayerHud.razor.scss";
	private Panel styledRoot;

	// A replacement native root may arrive without a new player readout.
	partial void EnsureHudSheet()
	{
		var root = Panel;
		if ( !root.IsValid() || root.IsDeleting || ReferenceEquals( styledRoot, root ) ) return;
		styledRoot = root;
		rendered = null;
		mountRevision++;
		root.Style.PointerEvents = PointerEvents.None;
		root.Style.Position = PositionMode.Absolute;
		root.Style.Left = Length.Pixels( DrnHudMount.BarEdge );
		root.Style.Bottom = Length.Pixels( DrnHudMount.PieceBottom );
		root.StyleSheet.Load( HudSheet );
	}

	partial void CheckFace( float scale, ref bool valid )
	{
		valid = false;
		if ( !ReferenceEquals( styledRoot, Panel ) ) return;
		foreach ( var face in Card.Children )
		{
			if ( !face.IsValid() || face.IsDeleting || !face.IsVisible || !face.HasClass( "card" ) ) continue;
			var rect = face.Box.Rect;
			valid = System.Math.Abs( rect.Width - FaceWidth() / scale ) <= 1.5f &&
				rect.Height >= FaceHeight() / scale - 1.5f;
			return;
		}
	}

	// The M menu, roster and inventory cover the screen and show the same facts. Fade the card instead of
	// removing it, so it keeps suppressing the stock vitals and keeps its layout for the hotbar.
	internal static bool MenuCovers( Scene scene ) => scene.IsValid() &&
		(CityOverlay.ActiveOverlay( scene ) != null || scene.Get<DrnScoreboard>().IsValid() || Inventory.IsOpen ||
		 (SpawnMenuHost.IsOpen && SpawnMenuHost.GetActiveMode() is not ContextMenuHost));

	// hud.background (Settings › HUD, applied live): how solid the panel behind the HUD is. Settings reads walk the saved
	// record, so sample a few times a second and immediately when the settings revision moves.
	private static int backgroundRevision = -1;
	private static double backgroundSampledAt = double.MinValue;
	private static float settingBackground = .85f;
	internal static float SettingBackground
	{
		get
		{
			var now = RealTime.NowDouble;
			if ( DrnPlayerSettings.Revision == backgroundRevision && now - backgroundSampledAt < 0.25 ) return settingBackground;
			try { settingBackground = System.Math.Clamp( DrnPlayerSettings.Percent( "hud.background" ), 70, 100 ) / 100f; }
			catch ( System.Exception ) { settingBackground = .85f; }
			backgroundRevision = DrnPlayerSettings.Revision;
			backgroundSampledAt = now;
			return settingBackground;
		}
	}

	// The one scale of every HUD piece: the interface size, less only where the screen is too narrow for the bar.
	private float screenWidth, factor = 1; // drawing units; DrnHudMount.PieceFactor
	internal float DrawnScale( float width ) => DrnHudMount.PieceScale( width, DrnThemeSheet.MenuScale );

	protected override void OnUpdate()
	{
		base.OnUpdate();
		var root = Panel;
		if ( !root.IsValid() || root.IsDeleting ) return;
		root.SetClass( "drn-reduced-motion", DrnThemeSheet.ReducedMotion );
		// Bottom middle.
		var screen = 0f;
		if ( root.Parent is { } host && host.ScaleFromScreen > 0 )
		{
			factor = DrnHudMount.PieceFactor( host.Box.ClipRect.Height * host.ScaleFromScreen );
			screen = host.Box.ClipRect.Width * host.ScaleFromScreen / factor;
		}
		screenWidth = screen;
		if ( screen > 0 )
		{
			// Whole screen pixels: a fraction is rounded up, which puts the card off the slot strip drawn over it.
			var left = Length.Pixels( System.MathF.Round( DrnHudMount.PieceLeft( screen, DrawnScale( screen ) ) * factor ) );
			if ( root.Style.Left != left ) root.Style.Left = left;
			var bottom = Length.Pixels( System.MathF.Round( DrnHudMount.PieceBottom * factor ) );
			if ( root.Style.Bottom != bottom ) root.Style.Bottom = bottom;
		}
		var opacity = MenuCovers( Scene ) ? 0f : 1f;
		if ( root.Style.Opacity != opacity ) root.Style.Opacity = opacity;
	}

	protected override void OnTreeBuilt()
	{
		base.OnTreeBuilt();
		EnsureHudSheet();
	}

	// The whole HUD piece as drawn, in screen pixels, for a panel that has to stay off it (notices over the C menu). Its
	// panels' own Box.Rect is the layout before the transform. The piece scales from its bottom left corner.
	internal static Rect? CardDrawn( Scene scene )
	{
		var hud = scene.IsValid() ? scene.Get<DrnPlayerHud>() : null;
		if ( !hud.IsValid() || hud.Card is not { } card || !card.IsValid() || !card.IsVisible ) return null;
		var rect = card.Box.Rect;
		if ( rect.Height <= 0 ) return null;
		var drawn = hud.DrawnScale( hud.screenWidth ) * hud.factor;
		return new Rect( rect.Left, rect.Bottom - rect.Height * drawn, rect.Width * drawn, rect.Height * drawn );
	}

	// The top of the HUD piece as drawn, in screen pixels, for a panel that has to end above it (the C object card).
	// With <paramref name="beside"/>, only when the piece reaches under that panel's columns. The piece is scaled by a
	// transform from its bottom left corner, so its layout rect alone is not what is seen.
	internal static float? CardTop( Scene scene, Rect? beside = null )
	{
		var hud = scene.IsValid() ? scene.Get<DrnPlayerHud>() : null;
		if ( !hud.IsValid() || hud.Card is not { } card || !card.IsValid() || !card.IsVisible ) return null;
		var rect = card.Box.Rect;
		if ( rect.Height <= 0 ) return null;
		var drawn = hud.DrawnScale( hud.screenWidth ) * hud.factor;
		if ( beside is { } other && (rect.Left >= other.Right || rect.Left + rect.Width * drawn <= other.Left) ) return null;
		return rect.Bottom - rect.Height * drawn;
	}
}
#endif
