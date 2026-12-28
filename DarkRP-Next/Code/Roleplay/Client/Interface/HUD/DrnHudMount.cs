#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>One local, scene-owned screen for the lifetime of an RP client session.</summary>
internal sealed partial class DrnHudMount : GameObjectSystem
{
	private GameObject screen;
	private ScreenPanel panel;
	private DrnPlayerHud view;
	private Player pawn;
	private System.Guid recipientId;
	private long account;
	private Connection recipient;
	private GameManager manager;
	private bool ran;

	public DrnHudMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor ) return;
		Listen( Stage.StartUpdate, 0, UpdateMount, "DarkRP Next HUD" );
		Listen( Stage.FinishUpdate, 2, ReadShortcut, "DarkRP shortcuts after tools" );
	}

	internal static bool InSession( Scene scene, Connection local ) =>
		scene.IsValid() && !scene.IsDestroyed && scene == Game.ActiveScene &&
		Networking.IsActive && !Game.IsOnMenu && local is { IsActive: true } &&
		CityOverlay.HasSession( GameManager.Current, local.Id );

	private void UpdateMount()
	{
		FollowScreenSize();
		var local = Connection.Local;
		if ( !InSession( Scene, local ) )
		{
			Release();
			ReleaseDead();
			ReleaseNotices();
			ReleaseKills();
			return;
		}
		ran = true;
		DriveKills();

		// A replacement pawn can start before its predecessor is destroyed. Retire the
		// previous tree even when the connection, manager and displayed values match.
		var current = Player.FindLocalPlayer();
		if ( local.Id == System.Guid.Empty || !current.IsValid() || !current.Active ||
			!current.IsLocalPlayer || current.GameObject.IsDestroyed || current.Scene != Scene ||
			!ReferenceEquals( current.Network.Owner, local ) )
		{
			Release();
			if ( local.Id != System.Guid.Empty ) ShowWhileDead();
			else ReleaseDead();
			return;
		}

		ReleaseDead();

		// A replacement ScreenPanel can already be attached before the next update.
		// Keep that screen and its settings when only the component changed.
		if ( screen.IsValid() && !screen.IsDestroyed && screen.Scene == Scene && !panel.IsValid() )
			panel = screen.GetComponent<ScreenPanel>( true );

		if ( screen.IsValid() && !screen.IsDestroyed && screen.Scene == Scene &&
			panel.IsValid() && panel.GameObject == screen && KeepsSlot() &&
			ReferenceEquals( pawn, current ) &&
			recipientId == local.Id && account == local.SteamId.Value &&
			view.GameObject == screen && ReferenceEquals( recipient, local ) &&
			ReferenceEquals( manager, GameManager.Current ) )
		{
			UpdateDisplayOwner();
			UpdateWeaponBar();
			RecoverOwnerState();
			UpdateWorldHints();
			return;
		}

		Release();
		// Respect an existing addon mount, including one surviving a system reload.
		if ( Scene.Get<DrnPlayerHud>().IsValid() ) return;

		pawn = current;
		recipientId = local.Id;
		account = local.SteamId.Value;
		recipient = local;
		manager = GameManager.Current;
		screen = new GameObject( true, "DarkRP Next HUD" )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
		};
		panel = screen.AddComponent<ScreenPanel>();
		panel.ZIndex = 1;
		// One layout unit per screen pixel: the engine rounds every scaled length up, which grew the piece and padded its
		// two sides unevenly at any height but 1080. The piece sizes itself by its own transform (PieceFactor).
		panel.AutoScreenScale = false;
		panel.Scale = 1f;
		view = screen.AddComponent<DrnPlayerHud>();
	}

	// A disabled view can rejoin after another mount took the slot. Respect the
	// same scene winner as DrnPlayerHud.Eligible without overriding a manual hide.
	private bool KeepsSlot() => view.IsValid() && (!view.Active ||
		ReferenceEquals( Scene.Get<DrnPlayerHud>(), view ));

	partial void FollowScreenSize();
	partial void UpdateWeaponBar();
	partial void ReleaseWeaponBar();
	partial void UpdateWorldHints();
	partial void ReleaseWorldHints();
	partial void ReleaseNotices();

	private void Release()
	{
		ReleaseDisplayOwner();
		ReleaseWeaponBar();
		ReleaseWorldHints();
		// A newer HUD may have inherited the same screen before our disposal.
		// Relinquish that container and disable only our own view.
		if ( view.IsValid() && view.GameObject != screen ) view = null;
		if ( screen.IsValid() )
		{
			foreach ( var other in screen.GetComponents<DrnPlayerHud>( true ) )
			{
				if ( !other.IsValid() || ReferenceEquals( other, view ) ) continue;
				screen = null;
				break;
			}
		}
		if ( view.IsValid() ) view.Enabled = false;
		if ( screen.IsValid() ) screen.Destroy();
		view = null;
		panel = null;
		pawn = null;
		recipientId = default;
		account = default;
		screen = null;
		recipient = null;
		manager = null;
	}

	public override void Dispose()
	{
		// A card held for this session (a tool's progress) must not follow the player into the next one.
		// A scene made only to draw a picture (a prop thumbnail) has a mount too: closing it must not empty the player's notices.
		if ( ran ) DrnNotify.Queue.Clear();
		Release();
		ReleaseDead();
		ReleaseKills();
		ReleaseNotices();
		displayOwner?.Dispose();
		base.Dispose();
	}
}
#endif
