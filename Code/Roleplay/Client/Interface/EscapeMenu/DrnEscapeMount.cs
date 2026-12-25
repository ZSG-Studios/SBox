using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Takes an Escape nobody else wanted and shows the DarkRP Next Esc menu. It runs last in the frame, after every screen
/// of ours has had its chance to close, and before the engine decides to show its own menu.
/// </summary>
internal sealed class DrnEscapeMount : GameObjectSystem
{
#if !SERVER
	private const int Patience = 30;
	private static (string Page, bool Controls, int Frames)? next;
	private static bool opened;
	private static bool askedClose;
	private static int recheck;
#endif

	public DrnEscapeMount( Scene scene ) : base( scene )
	{
#if !SERVER
		next = null;
		askedClose = false;
		recheck = 0;
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		Listen( Stage.FinishUpdate, 1000, Run, "DarkRP Next Esc menu" );
#endif
	}

#if !SERVER
	/// <summary>A page picked in the Esc menu opens on a later frame, once that menu is gone.</summary>
	internal static void OpenNext( string page, bool controls )
	{
		next = (page, controls, Patience);
		opened = false;
	}

	private void Run()
	{
		if ( Scene != Game.ActiveScene ) return;
		ContinueRoute();
		WatchSpawnMenu();
		if ( !Input.EscapePressed ) return;
		// Q or C is up: Escape closes it, so a menu left pinned with nothing to see never leaves Escape dead.
		if ( SpawnMenuHost.IsOpen )
		{
			// Still up after being asked: the press is left alone, so the engine menu can always be reached.
			if ( askedClose ) return;
			askedClose = true;
			Input.EscapePressed = false;
			// A held key closes it on release.
			if ( SpawnKeyHeld() ) return;
			Popup.CloseAll();
			Scene.Get<SpawnMenuHost>()?.TogglePin();
			recheck = 2;
			return;
		}
		// Taken only if our menu really opens; otherwise the engine gets it as before.
		Input.EscapePressed = false;
		if ( !DrnEscapeMenu.TryOpen() ) Input.EscapePressed = true;
	}

	private static bool SpawnKeyHeld() => Input.Down( "spawnmenu" ) || Input.Down( "inspectmenu" );

	private void WatchSpawnMenu()
	{
		if ( !SpawnMenuHost.IsOpen )
		{
			askedClose = false;
			recheck = 0;
			return;
		}
		// TogglePin pins a menu that only a popup was holding up. The popup is closed by now, so once more closes it.
		if ( recheck > 0 && --recheck == 0 && !SpawnKeyHeld() ) Scene.Get<SpawnMenuHost>()?.TogglePin();
	}

	private void ContinueRoute()
	{
		if ( next is not { } want ) return;
		next = want.Frames > 0 ? want with { Frames = want.Frames - 1 } : null;
		if ( !opened )
		{
			opened = DrnMenu.ShowPage( want.Page );
			if ( opened && !want.Controls ) next = null;
			return;
		}
		// Controls is a section of Settings: choose it once the page is mounted.
		var tabs = Scene.GetAllComponents<DrnMenuShell>().Where( shell => shell.Panel.IsValid() )
			.SelectMany( shell => shell.Panel.Descendants ).OfType<DrnSettings>()
			.SelectMany( page => page.Descendants ).OfType<DrnTabs>()
			.FirstOrDefault( t => t.Items?.Any( item => item.Id == "Controls" ) == true );
		if ( tabs is null ) return;
		tabs.Changed?.Invoke( "Controls" );
		next = null;
	}
#endif
}
