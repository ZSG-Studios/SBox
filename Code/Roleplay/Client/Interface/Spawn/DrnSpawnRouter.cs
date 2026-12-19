using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Installs the DarkRP Next Q and C presentation on the Sandbox <see cref="SpawnMenuHost"/> without editing it.
/// Q always opens <see cref="DrnSpawnCatalogue"/>: any other spawn mode (the inherited <see cref="SpawnMenu"/> and its pages
/// included) is hidden and switched away in the frame it becomes active, so no key reaches the Sandbox menu.
/// C keeps <see cref="ContextMenuHost"/> for world selection and drag, shows a <see cref="DrnObjectCard"/>,
/// and hides the inherited tools panel, settings menu bar and right-click popup.
/// </summary>
public sealed class DrnSpawnRouter : GameObjectSystem<DrnSpawnRouter>
{
	private const string CardSheet = "/Roleplay/Client/Interface/Spawn/DrnObjectCard.razor.scss";
	private const string WheelSheet = "/Roleplay/Client/Interface/Spawn/DrnBuilderWheel.razor.scss";
	private DrnObjectCard card;
	private DrnBuilderWheel wheel;
	private DrnPickLayer pickLayer;
	private Panel sheetHost;
	private ScreenPanel scaledScreen;
	private float scaleWritten = 1f;
	private const string HideSheet = "/Roleplay/Client/Interface/Spawn/DrnSpawnHide.scss";

	public DrnSpawnRouter( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 20, Update, "DarkRP Next spawn menu" );
		// From scene start, so Utilities · Undo knows when each entry was made and which Q item made it.
		if ( !Application.IsDedicatedServer && !scene.IsEditor ) DrnSpawnUndo.Subscribe();
	}

	private void Update()
	{
		if ( Application.IsDedicatedServer || Scene.IsEditor || !ReferenceEquals( Scene, Game.ActiveScene ) ) return;
		var host = Scene.Get<SpawnMenuHost>();
		if ( host is null || !host.Panel.IsValid() ) { Release(); return; }

		MountWheel();
		LoadHideSheet( host.Panel );
		ApplyMenuScale( host );

		var mode = SpawnMenuHost.GetActiveMode();
		// Any mode other than ours and C (Sandbox's SpawnMenu with its props, NPC, weapon, save, dupe, limits,
		// cloud, mount and workshop pages) is replaced in the same frame, open or closed, before the UI draws.
		// Switching with remember also makes Q reopen the catalogue. C itself is left alone, so a held C never jumps to Q.
		if ( mode is not null && mode is not DrnSpawnCatalogue && mode is not ContextMenuHost )
		{
			mode.Style.Display = DisplayMode.None;
			SpawnMenuHost.SwitchMode( nameof( DrnSpawnCatalogue ) );
			mode = SpawnMenuHost.GetActiveMode();
		}

		if ( mode is not ContextMenuHost context || !context.IsValid() ) { Release(); return; }
		Attach( context );
	}

	// One builder shape wheel on the HUD canvas; it shows itself only while the builder tool's wheel is open.
	private void MountWheel()
	{
		var canvas = Scene.Get<HudLayer>()?.Canvas;
		if ( !canvas.IsValid() ) return;
		if ( wheel.IsValid() && !wheel.IsDeleting && wheel.Parent == canvas ) return;
		wheel?.Delete( true );
		wheel = canvas.AddChild<DrnBuilderWheel>();
		try { wheel.StyleSheet.Load( WheelSheet ); }
		catch ( Exception ) { Log.Warning( "DarkRP Next builder wheel could not load its stylesheet." ); }
	}

	// One sheet on the host panel hides the stock Q, pips, C tools panel and settings bar from the frame each is created.
	private void LoadHideSheet( Panel hostPanel )
	{
		if ( ReferenceEquals( hostPanel, sheetHost ) ) return;
		sheetHost = hostPanel;
		try { hostPanel.StyleSheet.Load( HideSheet ); }
		catch ( Exception ) { Log.Warning( "DarkRP Next could not load the spawn menu hide sheet." ); }
	}

	// The Q and C menus live on Sandbox's own HUD screen, not on an M-menu overlay screen, so Interface scale
	// (Settings · Appearance) is applied here, live. Only the factor this router wrote is changed: anything else
	// that sets the screen's Scale (the dev viewport preview) keeps its own part.
	private void ApplyMenuScale( SpawnMenuHost host )
	{
		var screen = host.GameObject.Components.GetInAncestorsOrSelf<ScreenPanel>();
		if ( !screen.IsValid() ) return;
		if ( !ReferenceEquals( screen, scaledScreen ) ) { scaledScreen = screen; scaleWritten = 1f; }
		var want = DrnThemeSheet.MenuScale;
		if ( !float.IsFinite( want ) || want <= 0f ) want = 1f;
		if ( MathF.Abs( want - scaleWritten ) < 0.0001f || screen.Scale <= 0f ) return;
		screen.Scale = screen.Scale / scaleWritten * want;
		scaleWritten = want;
	}

	private void ResetMenuScale()
	{
		if ( scaledScreen.IsValid() && scaledScreen.Scale > 0f ) scaledScreen.Scale /= scaleWritten;
		scaledScreen = null;
		scaleWritten = 1f;
	}

	private void Attach( ContextMenuHost context )
	{
		// The pick layer replaces the hidden pips for hover and click selection; added first so the card sits above it.
		if ( !pickLayer.IsValid() || pickLayer.IsDeleting || pickLayer.Parent != context )
		{
			pickLayer?.Delete( true );
			pickLayer = context.AddChild<DrnPickLayer>();
		}

		if ( !card.IsValid() || card.IsDeleting || card.Parent != context )
		{
			card?.Delete( true );
			card = context.AddChild<DrnObjectCard>();
			try { card.StyleSheet.Load( CardSheet ); }
			catch ( Exception ) { Log.Warning( "DarkRP Next object card could not load its stylesheet." ); }
		}

		// Sandbox's right-click popup only opens from a pip, and pips are hidden; this is a safety net in case one still opens.
		CloseSandboxPopups( context );

		// Also hidden inline (the sheet already hides them): the tools panel, the settings menu bar (Client, NPCs,
		// Server and addon menus) and the pip overlay. The card, the Q Tools tab and Settings replace them.
		Hide( context.ToolsParent );
		foreach ( var child in context.Children )
			if ( child.HasClass( "settings-bar" ) ) Hide( child );
		if ( context.Inspector.IsValid() )
			foreach ( var child in context.Inspector.Children )
				if ( child.HasClass( "pip-overlay" ) ) Hide( child );
	}

	private static void Hide( Panel panel )
	{
		if ( panel.IsValid() && panel.Style.Display != DisplayMode.None ) panel.Style.Display = DisplayMode.None;
	}

	private static void CloseSandboxPopups( ContextMenuHost context )
	{
		var layer = context.FindPopupPanel();
		if ( !layer.IsValid() ) return;
		foreach ( var menu in layer.Children.OfType<Sandbox.UI.Menu>().Where( m => m.IsValid() && !m.IsDeleting ).ToList() )
			menu.Delete( true );
	}

	private void Release()
	{
		if ( card.IsValid() ) card.Delete( true );
		card = null;
		if ( pickLayer.IsValid() ) pickLayer.Delete( true );
		pickLayer = null;
	}

	public override void Dispose()
	{
		Release();
		ResetMenuScale();
		if ( wheel.IsValid() ) wheel.Delete( true );
		wheel = null;
		base.Dispose();
	}
}
