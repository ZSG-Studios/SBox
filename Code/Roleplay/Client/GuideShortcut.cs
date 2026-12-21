#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Local guide shortcut, independent of whether the HUD is drawn.</summary>
internal sealed partial class GuideShortcut : GameObjectSystem
{
	private static ulong? toggledFrame;
	/// <summary>The player's DarkRP menu key (default M). DrnControls applies modifiers, Off and conflicts.</summary>
	internal static bool CityPressed => !DrnKeyCapture.HoldsKeys && (DrnControls.Pressed( DrnControl.City ) || DrnControls.Pressed( DrnControl.CityAlternate ));
	internal static string CityKeys => DrnControls.Labels( DrnControl.City, DrnControl.CityAlternate );
	internal static void MarkToggle() => toggledFrame = Application.FrameCount;
	// The hint teaches the key: it shows for the first minutes of a session and stops once the menu has been opened.
	private const double HintSeconds = 300;
	private static bool menuSeen;
	private static double? hintStarted;
	private static bool HintRetired()
	{
		var now = RealTime.NowDouble;
		hintStarted ??= now;
		return menuSeen || now - hintStarted.Value > HintSeconds;
	}
	private CityOverlay.Audience audience;
	private Panel hint;
	private int displayedTheme;
	private bool displayedHover;
	private bool hintInteractive;
	private bool waitForUiPointerRelease;
	private string language, displayedKeys;
	private bool? displayedPointer;
	private bool displayedController, displayedSpawnRoute;
	private double bindingRefreshAt;
	private const double BindingRefreshSeconds = 1;

	public GuideShortcut( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor ) return;
		Listen( Stage.StartUpdate, 0, UpdateGuide, "DarkRP guide shortcut" );
	}

	private static bool CurrentScene( Scene scene ) =>
		scene.IsValid() && !scene.IsDestroyed && ReferenceEquals( scene, Game.ActiveScene );
	internal static bool IsShortcutHint( Panel panel ) => panel?.HasClass( "drn-guide-shortcut" ) == true;

	private static bool UiOwnsInput( Scene scene, DrnMenuShell guide )
	{
		// The roster runs first and can open before its panel takes focus.
		if ( scene.GetSystem<RosterShortcut>()?.Mounted == true ) return true;
		if ( SpawnMenuHost.IsOpen || Inventory.IsOpen || Input.Down( "Score" ) || Input.Down( "ToolMenu" ) ||
			Input.Down( "SpawnMenu" ) || Input.Down( "InspectMenu" ) ||
			InputFocus.Current is TextEntry || InputFocus.Next is TextEntry ) return true;

		// The HUD shortcut may itself receive Tab focus. Every unrelated focused
		// control is an independent UI owner while no guide is already open.
		if ( guide == null && ((InputFocus.Current != null && !IsShortcutHint( InputFocus.Current ))
			|| (InputFocus.Next != null && !IsShortcutHint( InputFocus.Next ))) ) return true;
		if ( scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput ) ) return true;
		return !ReferenceEquals( CityOverlay.ActiveOverlay( scene ), guide ) ||
			CityOverlay.ReportOpen( scene ) || PrivateReplies.CoversQuote( scene );
	}

	private static bool Available( Scene scene, DrnMenuShell guide )
	{
		if ( !CurrentScene( scene ) || scene.IsEditor ||
			!Networking.IsActive || Game.IsOnMenu || Game.IsMainMenuVisible || Input.Suppressed ||
			Connection.Local is not { } local || local.Id == Guid.Empty ||
			!CityOverlay.HasLiveRecipient( GameManager.Current, local.Id ) ) return false;

		if ( Input.EscapePressed || Input.Pressed( "Chat" ) || PrivateReplies.KeyPressed ||
			UiOwnsInput( scene, guide ) ) return false;
		return true;
	}

	// The guide receives its own keys at scene start, before it suppresses gameplay input.
	internal static bool TryToggle( Scene scene, DrnMenuShell guide )
	{
		// DrnControls checks the exact chord, Off, conflicts and text fields. F4 still works through `bind f4 rp_help`.
		if ( !CityPressed || toggledFrame == Application.FrameCount || !Available( scene, guide ) ) return false;

		menuSeen = true;
		toggledFrame = Application.FrameCount;
		DrnMenu.Toggle();
		Input.Suppressed = true;
		return true;
	}

	partial void CheckInventoryShortcut( ref bool opened );
	partial void CheckPartyShortcut( ref bool opened );

	private void UpdateGuide()
	{
		var scene = Scene;
		if ( CurrentScene( scene ) && UiOwnsInput( scene, null ) ) waitForUiPointerRelease = true;
		else if ( !Mouse.Active ) waitForUiPointerRelease = false;
		var opened = TryToggle( scene, null );
		if ( !opened ) CheckInventoryShortcut( ref opened );
		if ( !opened ) CheckPartyShortcut( ref opened );
		if ( opened || HintRetired() || !GamePreferences.DrawHud || !Available( scene, null ) ||
			!Hud.IsVisible( HudElement.InteractionHints ) )
		{
			HideHint();
			return;
		}

		var canvas = scene.Get<HudLayer>()?.Canvas;
		if ( !canvas.IsValid() || canvas.IsDeleting || !canvas.IsVisible || Connection.Local is not { } local )
		{
			HideHint();
			return;
		}
		// A just-closed menu, city overlay or private reader can report its intentional pointer for one more
		// update. Keep the HUD node passive until gameplay observes the release,
		// otherwise the replacement button can capture that transition itself.
		var pointerActive = Mouse.Active && !waitForUiPointerRelease;
		var newHint = !hint.IsValid() || hint.IsDeleting || hint.Parent != canvas || audience?.IsCurrent != true
			|| hintInteractive != pointerActive;
		if ( newHint )
		{
			HideHint();
			audience = new( GameManager.Current, local, local.Id );
			var shown = CreateShortcut( canvas, pointerActive );
			hint = shown;
			hintInteractive = pointerActive;
			var shownScene = scene;
			var shownCanvas = canvas;
			if ( shown is Button ) shown.AddEventListener( "onclick", () =>
			{
				if ( !ReferenceEquals( shown, hint ) || !shown.IsValid() || shown.IsDeleting || !shown.IsVisible ||
					!shownCanvas.IsValid() || shownCanvas.IsDeleting || !shownCanvas.IsVisible || !ReferenceEquals( shownScene, Scene ) ||
					!Mouse.Active || audience?.IsCurrent != true || toggledFrame == Application.FrameCount ||
					!GamePreferences.DrawHud || !Hud.IsVisible( HudElement.InteractionHints ) ||
					!Available( shownScene, null ) || !ReferenceEquals( shown.Parent, shownCanvas ) ||
					!ReferenceEquals( shownScene.Get<HudLayer>()?.Canvas, shownCanvas ) ) return;
				menuSeen = true;
				DrnMenu.Toggle();
				Input.Suppressed = true;
			} );
		}
		var hovered = false;
#if SANDBOX
		hovered = pointerActive && hint.HasHovered;
#endif
		if ( newHint || displayedTheme != DrnTheme.Revision || displayedHover != hovered )
		{
			PaintShortcut( hint, pointerActive, hovered, DrnTheme.Current );
			displayedTheme = DrnTheme.Revision;
			displayedHover = hovered;
		}

		var code = Game.Language?.SelectedCode;
		var english = string.IsNullOrWhiteSpace( code ) || code.StartsWith( "en", StringComparison.OrdinalIgnoreCase );
		var controller = english && Input.UsingController;
		var now = RealTime.NowDouble;
		var keys = displayedKeys ?? "";
		// Raw keyboard reservations can change without a new panel or a device switch.
		if ( english || newHint || displayedKeys == null || language != code ||
			!double.IsFinite( now ) || now >= bindingRefreshAt )
		{
			// The player's menu keys from DrnControls (default M). F-keys only work through a console bind to rp_help.
			keys = controller ? "" : CityKeys;
			bindingRefreshAt = double.IsFinite( now ) ? now + BindingRefreshSeconds : 0;
		}
		var spawnRoute = english && keys.Length == 0 && !pointerActive && HasSpawnRoute( scene, controller );
		hint.Style.PointerEvents = hintInteractive && Mouse.Active ? PointerEvents.All : PointerEvents.None;
		if ( !newHint && language == code && displayedPointer == pointerActive && displayedKeys == keys &&
			displayedController == controller && displayedSpawnRoute == spawnRoute ) return;

		language = code;
		displayedKeys = keys;
		displayedPointer = pointerActive;
		displayedController = controller;
		displayedSpawnRoute = spawnRoute;
		var french = language?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		var noRoute = english && !pointerActive && keys.Length == 0 && !spawnRoute;
		var text = noRoute ? "DarkRP home"
			: string.IsNullOrWhiteSpace( keys )
				? displayedPointer == true
					? (french ? "Menu DarkRP" : "DarkRP menu")
					: (french ? "Menu d’apparition\nAccueil DarkRP" : "Spawn Menu\nDarkRP home")
				: $"{keys} · " + (french ? "Menu DarkRP" : "DarkRP menu");
		if ( hint is Button button ) button.Text = text;
		else if ( hint is Label label ) label.Text = text;
		hint.Tooltip = noRoute ? "No Home shortcut detected for this device."
			: controller ? (pointerActive ? "Open with the pointer" : "Look for DarkRP home in the Spawn Menu")
			: string.IsNullOrWhiteSpace( keys )
			? displayedPointer == true
				? (french ? "Ouvrir avec le pointeur • M est déjà attribuée"
					: "Open with the pointer • M is already assigned")
				: (french ? "Ouvrez le menu d’apparition, puis choisissez Accueil DarkRP • M est déjà attribuée"
					: "Open Spawn Menu, then choose DarkRP home • M is already assigned")
			: (french ? $"Ouvrir le menu DarkRP • Clavier : {keys}" : $"Open the DarkRP menu • Keyboard: {keys}");
	}

	// A menu action is a route to the launcher. The menu owns the Home button.
	private static bool HasSpawnRoute( Scene scene, bool controller )
	{
		var origin = Input.GetButtonOrigin( "SpawnMenu" )?.Trim();
		if ( string.IsNullOrWhiteSpace( origin ) ||
			string.Equals( origin, "None", StringComparison.OrdinalIgnoreCase ) ||
			string.Equals( origin, "Unbound", StringComparison.OrdinalIgnoreCase ) ) return false;
		var host = scene.Get<SpawnMenuHost>();
		return host.IsValid() && host.Panel.IsValid() && !host.Panel.IsDeleting &&
			(!controller || Input.GetGlyph( "SpawnMenu", InputGlyphSize.Medium, false ).IsValid());
	}

	private static Panel CreateShortcut( Panel canvas, bool pointerActive )
	{
		Panel shown;
		if ( pointerActive )
		{
			var createdButton = canvas.AddChild<Button>();
			createdButton.Icon = "location_city";
			shown = createdButton;
		}
		else
		{
			// Do not attach an interactive control until another UI has deliberately
			// unlocked the pointer. An always-live HUD button can otherwise keep the
			// cursor state that it observes alive and block gameplay mouse look.
			shown = canvas.AddChild<Label>();
		}
		shown.AddClass( "drn-guide-shortcut" );
		shown.StyleSheet.Load( "/Roleplay/Client/GuideShortcut.scss" );
		return shown;
	}

	private static void PaintShortcut( Panel shown, bool pointerActive, bool hovered, DrnTheme.Palette colors )
	{
		// The HUD left stack reserves room below this keycap while it is visible.
		var placement = pointerActive
			? "pointer-events:all;"
			: "pointer-events:none; cursor:default;";
		var fill = hovered ? colors.Accent : pointerActive ? colors.Raised : colors.Panel;
		var ink = hovered ? colors.AccentInk : colors.Text;
		shown.Style.Set( placement + $" background-color:{fill}; color:{ink}; border-color:{colors.Line};" );
	}

	private void HideHint()
	{
		if ( hint.IsValid() && !hint.IsDeleting ) hint.Delete( true );
		hint = null;
		audience = null;
	}

	public override void Dispose()
	{
		HideHint();
		base.Dispose();
	}
}
#endif

