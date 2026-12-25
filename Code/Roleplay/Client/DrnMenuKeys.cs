#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>The local player's keys that open the M menu (M, Inventory, the page keys), with or without a HUD.</summary>
internal sealed partial class DrnMenuKeys : GameObjectSystem
{
	private static ulong? toggledFrame;
	/// <summary>The player's DarkRP menu key (default M). DrnControls applies modifiers, Off and conflicts.</summary>
	internal static bool CityPressed => !DrnKeyCapture.HoldsKeys && (DrnControls.Pressed( DrnControl.City ) || DrnControls.Pressed( DrnControl.CityAlternate ));
	internal static string CityKeys => DrnControls.Labels( DrnControl.City, DrnControl.CityAlternate );
	internal static void MarkToggle() => toggledFrame = Application.FrameCount;
	private bool waitForUiPointerRelease;

	public DrnMenuKeys( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor ) return;
		Listen( Stage.StartUpdate, 0, UpdateKeys, "DarkRP menu keys" );
	}

	private static bool CurrentScene( Scene scene ) =>
		scene.IsValid() && !scene.IsDestroyed && ReferenceEquals( scene, Game.ActiveScene );

	private static bool UiOwnsInput( Scene scene, DrnMenuShell guide )
	{
		// The roster runs first and can open before its panel takes focus.
		if ( scene.GetSystem<RosterShortcut>()?.Mounted == true ) return true;
		if ( SpawnMenuHost.IsOpen || Inventory.IsOpen || Input.Down( "Score" ) || Input.Down( "ToolMenu" ) ||
			Input.Down( "SpawnMenu" ) || Input.Down( "InspectMenu" ) ||
			InputFocus.Current is TextEntry || InputFocus.Next is TextEntry ) return true;

		// Every focused control is an independent UI owner while no guide is already open.
		if ( guide == null && (InputFocus.Current != null || InputFocus.Next != null) ) return true;
		if ( scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput ) ) return true;
		return !ReferenceEquals( CityOverlay.ActiveOverlay( scene ), guide ) ||
			PrivateReplies.CoversQuote( scene );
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

		toggledFrame = Application.FrameCount;
		DrnMenu.Toggle();
		Input.Suppressed = true;
		return true;
	}

	partial void CheckInventoryShortcut( ref bool opened );
	partial void CheckPartyShortcut( ref bool opened );

	private void UpdateKeys()
	{
		var scene = Scene;
		if ( CurrentScene( scene ) && UiOwnsInput( scene, null ) ) waitForUiPointerRelease = true;
		else if ( !Mouse.Active ) waitForUiPointerRelease = false;
		var opened = TryToggle( scene, null );
		if ( !opened ) CheckInventoryShortcut( ref opened );
		if ( !opened ) CheckPartyShortcut( ref opened );
	}
}
#endif

