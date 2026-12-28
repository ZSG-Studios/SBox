#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Keeps our loading view up on a joined client from the moment the engine finishes loading the city until the
/// player has a body and the HUD under it is complete. The engine draws its own overlay above every game panel while it loads, so this waits
/// underneath and is what shows when that overlay goes. It never blocks loading or input.
/// </summary>
internal sealed class DrnArrival : GameObjectSystem, ISceneLoadingEvents
{
	// The server can refuse or delay a spawn (profile not ready). Never hide the city for longer than this.
	private const float GiveUpSeconds = 20f;
	// With a body, only the HUD's first values are missing. The player can already move, so never wait longer.
	private const float HudSeconds = 4f;

	private GameObject screen;
	private ScreenPanel panel;
	private DrnJoiningView view;
	private RealTimeSince uncovered;
	private RealTimeSince bodied;
	private bool done;

	public DrnArrival( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		Listen( Stage.FinishUpdate, 20, Check, "DarkRP Next arrival" );
	}

	private bool Joined => !Application.IsDedicatedServer && Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor &&
		ReferenceEquals( Scene, Game.ActiveScene ) && Networking.IsClient && !Game.IsOnMenu;

	private bool CanPlay()
	{
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Active && player.Scene == Scene && !player.GameObject.IsDestroyed;
	}

	private bool Settled() => CanPlay() && DrnHudMount.Complete( Scene );

	// Runs for a joining client's first city and for every later map change, before the engine hides its overlay.
	void ISceneLoadingEvents.AfterLoad( Scene loaded )
	{
		if ( ReferenceEquals( loaded, Scene ) ) Show();
	}

	private void Show()
	{
		if ( done || screen.IsValid() || !Joined ) return;
		// Already playing: nothing to cover, now or at a later death.
		if ( Settled() ) { done = true; return; }
		screen = new GameObject( true, "DarkRP Next arrival" )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
		};
		panel = screen.AddComponent<ScreenPanel>();
		panel.ZIndex = 500;
		uncovered = 0;
		bodied = 0;
		Mount();
	}

	private void Mount()
	{
		if ( view.IsValid() || !panel.IsValid() || panel.GetPanel() is not { } root || !root.IsValid() ) return;
		view = root.AddChild<DrnJoiningView>();
		view.Arriving = true;
		view.UseWordmark = true;
		view.Style.PointerEvents = PointerEvents.None;
		view.StyleSheet.Load( "/Roleplay/Client/Interface/Loading/DrnJoiningView.razor.scss" );
	}

	private void Check()
	{
		if ( done ) return;
		// The load event alone left a joined client uncovered, so the view is also put up from here.
		if ( !screen.IsValid() ) { Show(); return; }
		if ( !Joined || Settled() ) { Finish(); return; }
		// The limits count only time the player can see this view.
		if ( LoadingScreen.IsVisible ) uncovered = 0;
		if ( LoadingScreen.IsVisible || !CanPlay() ) bodied = 0;
		else if ( bodied > HudSeconds ) { Finish(); return; }
		if ( uncovered > GiveUpSeconds )
		{
			Log.Warning( $"No player after {GiveUpSeconds:0} seconds in the city. Removing the arrival screen." );
			Finish();
			return;
		}
		Mount();
	}

	private void Finish()
	{
		done = true;
		if ( screen.IsValid() ) screen.Destroy();
		screen = null;
		panel = null;
		view = null;
	}

	// Leaving, a failed join and a map change all destroy the scene, which disposes this.
	public override void Dispose()
	{
		Finish();
		base.Dispose();
	}
}
#endif
