using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Editor only: lay out every screen panel as a real <c>W×H</c> game window would, whatever size the editor's play
/// viewport is. Measured in the Steam editor (2026-12-18): a ScreenPanel with AutoScreenScale draws at
/// <c>height / 1080</c> screen pixels per unit (both ScaleStrategy values), so a <c>W×H</c> window is a layout
/// <c>W·1080/H</c> units wide and 1080 high. Only the aspect ratio changes the layout: 1280×720 and 1920×1080 are identical.
/// The preview draws that layout in the top-left of the viewport, fitted, and shrinks the area every screen component
/// lays out in with a transparent right/bottom border on each root (the root ignores its own size), so right- and
/// bottom-anchored panels move too. A full-size absolute child (Sandbox's HudLayer, 100% × 100%) ignores that inset, so it gets the frame size explicitly. A panel's own Scale (Interface scale on the M menu and roster) is kept.
/// <c>rp_dev_viewport 0</c> restores. Code that reads <c>Screen.Width/Height</c> directly still sees the real
/// viewport; measure your panel's box instead.
/// </summary>
public sealed class DrnViewportPreview : Component
{
	private static int targetWidth, targetHeight;
	private readonly Dictionary<ScreenPanel, (bool Auto, float Scale)> original = new();
	// Per panel: its own factor (interface scale on the M menu and roster) and the Scale this preview last wrote.
	// If anything else changes Scale (a menu reopening at a new interface scale), the change is folded into the factor.
	private readonly Dictionary<ScreenPanel, (float Own, float Written)> applied = new();
	// Absolutely positioned children sized in % (Sandbox's HudLayer: width/height 100%) resolve against the root's full box,
	// ignoring the border inset, so they get the frame size explicitly. Value: the child's own inline Width/Height before.
	private readonly Dictionary<Panel, (Length? Width, Length? Height)> sized = new();

	/// <summary>The simulated window size, or (0, 0) when off.</summary>
	public static (int Width, int Height) Target => (targetWidth, targetHeight);

	[ConCmd( "rp_dev_viewport", Help = "Editor only: lay the UI out as a W×H window (e.g. 1280 720). 0 restores the real viewport." )]
	public static void Set( int width, int height = 0 )
	{
		if ( !Application.IsEditor ) return;
		var scene = Game.ActiveScene;
		if ( scene == null ) return;
		if ( width <= 0 || height <= 0 )
		{
			targetWidth = targetHeight = 0;
			foreach ( var preview in scene.GetAllComponents<DrnViewportPreview>() ) preview.Restore();
			Log.Info( "rp_dev_viewport: real viewport" );
			return;
		}
		targetWidth = Math.Clamp( width, 320, 7680 );
		targetHeight = Math.Clamp( height, 240, 4320 );
		if ( !System.Linq.Enumerable.Any( scene.GetAllComponents<DrnViewportPreview>() ) )
		{
			var host = scene.CreateObject();
			host.Name = "DrnViewportPreview";
			host.Flags |= GameObjectFlags.NotSaved;
			host.AddComponent<DrnViewportPreview>();
		}
		Log.Info( $"rp_dev_viewport: {targetWidth}×{targetHeight} = layout {LayoutWidth:0}×1080, drawn at {LayoutWidth * Fit():0}×{1080 * Fit():0} in a {Screen.Width:0}×{Screen.Height:0} viewport" );
	}

	/// <summary>Layout units across a real <c>W×H</c> window: 1080 high, width by aspect.</summary>
	private static float LayoutWidth => targetHeight <= 0 ? 0f : targetWidth * 1080f / targetHeight;

	/// <summary>Viewport pixels per layout unit: the simulated window fitted into the real viewport.</summary>
	private static float Fit() => targetWidth <= 0 ? 1f : MathF.Min( Screen.Width / LayoutWidth, Screen.Height / 1080f );

	protected override void OnUpdate() => Apply();
	protected override void OnPreRender() => Apply();

	protected override void OnDestroy()
	{
		Restore( destroying: true );
		base.OnDestroy();
	}

	private void Apply()
	{
		if ( !Application.IsEditor || targetWidth <= 0 ) return;
		var fit = Fit();
		if ( !(fit > 0f) ) return;
		var frameWidth = LayoutWidth * fit;
		var frameHeight = 1080f * fit;
		foreach ( var panel in Scene.GetAllComponents<ScreenPanel>() )
		{
			if ( !original.ContainsKey( panel ) ) original[panel] = (panel.AutoScreenScale, panel.Scale);
			var own = Own( panel );
			var scale = fit * own;
			panel.AutoScreenScale = false;
			panel.Scale = scale;
			applied[panel] = (own, scale);
			if ( panel.GetPanel() is not { } root ) continue;
			root.Style.BorderRightWidth = Length.Pixels( MathF.Max( 0f, (Screen.Width - frameWidth) / scale ) );
			root.Style.BorderBottomWidth = Length.Pixels( MathF.Max( 0f, (Screen.Height - frameHeight) / scale ) );
			root.Style.BorderRightColor = Color.Transparent;
			root.Style.BorderBottomColor = Color.Transparent;
			foreach ( var child in root.Children )
			{
				if ( !child.IsValid() ) continue;
				if ( !sized.ContainsKey( child ) )
				{
					if ( !FillsRoot( child ) ) continue;
					sized[child] = (child.Style.Width, child.Style.Height);
				}
				child.Style.Width = Length.Pixels( frameWidth / scale );
				child.Style.Height = Length.Pixels( frameHeight / scale );
			}
		}
	}

	/// <summary>An absolute child sized 100% × 100% of the root (a HUD layer), not a popup with its own size.</summary>
	private static bool FillsRoot( Panel child )
	{
		var style = child.ComputedStyle;
		if ( style?.Position != PositionMode.Absolute ) return false;
		return style.Width is { Unit: LengthUnit.Percentage } w && w.Value >= 99.9f &&
			style.Height is { Unit: LengthUnit.Percentage } h && h.Value >= 99.9f;
	}

	/// <summary>The panel's own scale factor, following outside changes since this preview last wrote Scale.</summary>
	private float Own( ScreenPanel panel )
	{
		if ( !applied.TryGetValue( panel, out var last ) )
			return original[panel].Scale > 0f ? original[panel].Scale : 1f;
		if ( last.Written > 0f && MathF.Abs( panel.Scale - last.Written ) > 0.0001f && panel.Scale > 0f )
			return last.Own * panel.Scale / last.Written;
		return last.Own;
	}

	private void Restore( bool destroying = false )
	{
		foreach ( var (panel, saved) in original )
		{
			if ( !panel.IsValid() ) continue;
			panel.AutoScreenScale = saved.Auto;
			// Keep any factor applied while previewing (a menu reopened at a new interface scale).
			panel.Scale = applied.ContainsKey( panel ) ? Own( panel ) : saved.Scale;
			if ( panel.GetPanel() is not { } root ) continue;
			root.Style.BorderRightWidth = null;
			root.Style.BorderBottomWidth = null;
			root.Style.BorderRightColor = null;
			root.Style.BorderBottomColor = null;
		}
		foreach ( var (child, saved) in sized )
		{
			if ( !child.IsValid() ) continue;
			child.Style.Width = saved.Width;
			child.Style.Height = saved.Height;
		}
		sized.Clear();
		original.Clear();
		applied.Clear();
		if ( !destroying && targetWidth <= 0 && GameObject.IsValid() ) GameObject.Destroy();
	}
}
