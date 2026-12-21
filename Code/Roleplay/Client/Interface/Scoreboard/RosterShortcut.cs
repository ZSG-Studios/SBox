#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Sole owner of the Score route. Hold Score (Tab) to show <see cref="DrnScoreboard"/>, release to close.
/// The Settings toggle (DrnControl.ScoreboardToggle, default O) or <c>rp_roster</c> opens it pinned; a click inside also pins it.
/// Pinned: Esc, Score or the toggle closes. Any other menu, chat or focus loss closes it at once.
/// </summary>
internal sealed partial class RosterShortcut : GameObjectSystem
{
	// Binding information is descriptive for the Help page. Only Update consumes input.
	internal readonly record struct RouteDescription( bool Verified, bool Controller, bool Stock,
		string ScoreOrigin, bool OReserved, bool CanHold, bool CanToggle );

	internal static RouteDescription Describe( Scene scene )
	{
		if ( !Gameplay( scene ) || Connection.Local is not { } local || !DrnRosterModel.Active( local ) ||
			!CityOverlay.HasLiveRecipient( GameManager.Current, local.Id ) ) return default;
		var system = scene.GetSystem<RosterShortcut>();
		if ( system == null || system.Mounted || !Hud.IsVisible( HudElement.Scoreboard ) ) return default;
		var overlay = CityOverlay.ActiveOverlay( scene );
		if ( overlay != null && !DrnMenu.IsOpen( scene ) ) return default;

		var pad = Input.UsingController;
		var origin = Input.GetButtonOrigin( "Score" );
		var verifiedDevice = !pad || Input.GetGlyph( "Score", InputGlyphSize.Medium, false ).IsValid();
		var free = !pad && DrnControls.State( DrnControl.ScoreboardToggle ) == DrnControlState.Ready;
		var ready = overlay == null && !Input.Down( "Score" ) && Blocker( scene ) == null;
		return ProjectRoute( true, pad, false, origin, verifiedDevice, free, ready, true );
	}

	internal static RouteDescription ProjectRoute( bool verified, bool controller, bool stock, string origin,
		bool verifiedDevice, bool free, bool ready, bool unmodified )
	{
		if ( !verified ) return default;
		origin = origin?.Trim();
		if ( stock || !verifiedDevice || string.IsNullOrEmpty( origin ) ||
			 origin.Equals( "None", System.StringComparison.OrdinalIgnoreCase ) ||
			 origin.Equals( "Unbound", System.StringComparison.OrdinalIgnoreCase ) ) origin = null;
		return new RouteDescription( true, controller, stock, origin, !controller && !free,
			ready && origin != null, ready && !controller && free && unmodified );
	}

	private DrnScoreboard board;
	private bool announced;
	private bool toggleRequested;

	public RosterShortcut( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		// Before GuideShortcut (0) and the HUD, so a spent Score/Esc edge never reaches them.
		Listen( Stage.StartUpdate, -1, Update, "DarkRP player roster" );
	}

	[ConCmd( "rp_roster", Help = "Toggle the DarkRP player roster. O when unassigned. Esc closes." )]
	public static void ToggleRoster()
	{
		var scene = Game.ActiveScene;
		if ( scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor )
			scene.GetSystem<RosterShortcut>()?.RequestToggle();
	}

	private void RequestToggle() => toggleRequested = true;

	internal bool Mounted => board.IsValid() && board.IsOpen;

	private static bool Gameplay( Scene scene ) =>
		!Application.IsDedicatedServer && DrnFocus.Has && scene.IsValid() && !scene.IsDestroyed &&
		!scene.IsEditor && scene == Game.ActiveScene && (Networking.IsActive || DrnDevSession.Active) && !Game.IsOnMenu &&
		!Game.IsMainMenuVisible && DrnRosterModel.Active( Connection.Local );

	// The player's toggle key from Settings (default O). Off, conflicting or typing reads as not pressed.
	private static bool TogglePressed() => DrnControls.Pressed( DrnControl.ScoreboardToggle );

	/// <summary>Another interface that owns input right now, or null. The roster never opens over it and closes for it.</summary>
	private static string Blocker( Scene scene )
	{
		if ( Input.Pressed( "Chat" ) ) return "chat";
		if ( SpawnMenuHost.IsOpen || Input.Down( "SpawnMenu" ) || Input.Down( "ToolMenu" ) || Input.Down( "InspectMenu" ) )
			return "build menu";
		if ( Inventory.IsOpen ) return "inventory";
		if ( CityOverlay.ActiveOverlay( scene ) != null || CityOverlay.ReportOpen( scene ) ) return "city overlay";
		foreach ( var replies in scene.GetAllComponents<PrivateReplies>() )
			if ( replies.HandlesInput || replies.CoversEditor ) return "replies";
		return null;
	}

	// Players reach only DarkRP Next UI. The inherited Sandbox scoreboard (still in system.scene) is
	// destroyed here at StartUpdate, before any component Update, so its OnUpdate (the only place it
	// reads Score and becomes visible) never runs: no key, command or join race can show it.
	private void RetireStockScoreboard()
	{
		foreach ( var stock in Scene.GetAll<global::Sandbox.UI.Scoreboard>() )
			if ( stock.IsValid() ) { stock.Enabled = false; stock.Destroy(); }
	}

	private void Update()
	{
		var toggle = toggleRequested;
		toggleRequested = false;
		RetireStockScoreboard();
		HideHintUnderMenu();

		if ( !Gameplay( Scene ) || !Hud.IsVisible( HudElement.Scoreboard ) )
		{
			quiet = 0;
			Close();
			return;
		}

		if ( Mounted )
		{
			UpdateOpen( toggle );
			return;
		}
		board = null;

		// Never open from a key typed into chat or another text field.
		if ( InputFocus.Current is TextEntry || InputFocus.Next is TextEntry || Blocker( Scene ) != null ) return;
		if ( Input.Pressed( "Score" ) ) { Mount( pinned: false ); return; }
		if ( toggle || TogglePressed() ) { Mount( pinned: true ); return; }
		Announce();
	}

	private void UpdateOpen( bool toggle )
	{
		if ( Blocker( Scene ) != null ) { Close(); return; }
		var focus = InputFocus.Current;
		if ( focus is TextEntry && !board.Owns( focus ) ) { Close(); return; }

		if ( Input.EscapePressed )
		{
			// Consume Esc so the pause menu does not open on the same press.
			Input.EscapePressed = false;
			Close();
			return;
		}

		if ( !board.Pinned )
		{
			if ( !Input.Down( "Score" ) ) Close();
			return;
		}

		if ( toggle || Input.Pressed( "Score" ) || (!board.Typing && TogglePressed()) ) Close();
	}

	private void Mount( bool pinned )
	{
		Close();
		foreach ( var stale in Scene.GetAll<DrnScoreboard>() ) stale.Dismiss();
		var screen = new GameObject( true, "DarkRP player roster" )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
		};
		var panel = screen.AddComponent<ScreenPanel>();
		panel.ZIndex = 250;
		// Interface scale (Settings · Appearance) applies when the roster opens, like the M menu.
		panel.Scale *= DrnThemeSheet.MenuScale;
		board = screen.AddComponent<DrnScoreboard>();
		board.CloseRequested = Close;
		board.Present( pinned );
		announced = true;
	}

	private void Close()
	{
		if ( board.IsValid() ) board.Dismiss();
		board = null;
	}

	// First-join hint: first join only (cookie drn.ui.roster.hintSeen), after a few quiet seconds in the city, never over a menu,
	// and taken down at once if a menu opens while it shows.
	private const float HintDelay = 4f, HintSeconds = 5f;
	// First join only: once shown, never again on this machine.
	private const string HintSeenKey = "drn.ui.roster.hintSeen";
	private RealTimeSince quiet;
	private NoticePanel hint;

	private void HideHintUnderMenu()
	{
		if ( !DrnPlayerHud.MenuCovers( Scene ) && Blocker( Scene ) == null ) return;
		quiet = 0;
		if ( hint.IsValid() ) hint.Dismiss();
		hint = null;
	}

	private void Announce()
	{
		announced |= Game.Cookies.Get( HintSeenKey, false );
		if ( announced ) return;
		if ( !GamePreferences.DrawHud || !Hud.IsVisible( HudElement.InteractionHints ) || DrnPlayerHud.MenuCovers( Scene ) )
		{
			quiet = 0;
			return;
		}
		if ( quiet < HintDelay ) return;
		var french = Game.Language?.SelectedCode?.StartsWith( "fr", System.StringComparison.OrdinalIgnoreCase ) == true;
		var label = DrnControls.Label( DrnControl.ScoreboardToggle );
		var key = label.Length > 0 ? label : "rp_roster";
		var caption = french ? $"Liste des joueurs · {key}" : $"Players · {key}";
		var origin = Input.GetButtonOrigin( "Score" )?.Trim();
		if ( !french && !string.IsNullOrEmpty( origin ) && !origin.Equals( "None", System.StringComparison.OrdinalIgnoreCase ) )
			caption = $"Players · Hold {origin}";
		hint = Notices.AddNotice( "groups", caption, HintSeconds );
		announced = hint != null;
		if ( announced ) Game.Cookies.Set( HintSeenKey, true );
	}

	public override void Dispose()
	{
		Close();
		base.Dispose();
	}
}
#endif
