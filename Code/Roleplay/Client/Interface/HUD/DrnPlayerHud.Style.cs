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
		root.Style.Bottom = Length.Pixels( DrnHudMount.BarEdge );
		root.StyleSheet.Load( HudSheet );
	}

	partial void CheckFace( bool compact, float scale, ref bool valid )
	{
		valid = false;
		if ( !ReferenceEquals( styledRoot, Panel ) ) return;
		foreach ( var face in Card.Children )
		{
			if ( !face.IsValid() || face.IsDeleting || !face.IsVisible || !face.HasClass( "card" ) ) continue;
			var rect = face.Box.Rect;
			valid = System.Math.Abs( rect.Width - FaceWidth( compact ) / scale ) <= 1.5f &&
				rect.Height >= FaceHeight( compact ) / scale - 1.5f;
			return;
		}
	}

	// The M menu, roster and inventory cover the screen and show the same facts. Fade the card instead of
	// removing it, so it keeps suppressing the stock vitals and keeps its layout for the hotbar.
	internal static bool MenuCovers( Scene scene ) => scene.IsValid() &&
		(CityOverlay.ActiveOverlay( scene ) != null || scene.Get<DrnScoreboard>().IsValid() || Inventory.IsOpen ||
		 (SpawnMenuHost.IsOpen && SpawnMenuHost.GetActiveMode() is not ContextMenuHost));

	// hud.scale (Settings › HUD, applied live). Settings reads walk the saved record, so sample
	// a few times a second and immediately when the settings revision moves.
	private static int scaleRevision = -1;
	private static double scaleSampledAt = double.MinValue;
	private static float settingScale = 1f;
	internal static float SettingScale
	{
		get
		{
			var now = RealTime.NowDouble;
			if ( DrnPlayerSettings.Revision == scaleRevision && now - scaleSampledAt < 0.25 ) return settingScale;
			try { settingScale = System.Math.Clamp( DrnPlayerSettings.Percent( "hud.scale" ), 50, 150 ) / 100f; }
			catch ( System.Exception ) { settingScale = 1f; }
			scaleRevision = DrnPlayerSettings.Revision;
			scaleSampledAt = now;
			return settingScale;
		}
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		var scale = SettingScale;
		if ( HudScale != scale ) HudScale = scale;
		var root = Panel;
		if ( !root.IsValid() || root.IsDeleting ) return;
		var opacity = MenuCovers( Scene ) ? 0f : 1f;
		if ( root.Style.Opacity != opacity ) root.Style.Opacity = opacity;
	}

	protected override void OnTreeBuilt()
	{
		base.OnTreeBuilt();
		EnsureHudSheet();
	}
}
#endif
