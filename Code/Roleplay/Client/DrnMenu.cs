using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The M menu's public front door. Code outside the menu shell calls these instead of the shell class itself, so the
/// shell can be renamed and reorganised without touching callers (R-11). Rail page ids are <see cref="PageIds"/>
/// plus registered addon tabs ("pack.id").
/// </summary>
public static partial class DrnMenu
{
	/// <summary>The built-in rail page ids, in rail order.</summary>
	public static ReadOnlySpan<string> PageIds => DrnMenuShell.ShellIds;

	/// <summary>True when the player's selected language is French (fr or fr-*). Kept translations branch on this.</summary>
	public static bool FrenchSelected() => DrnMenuShell.FrenchSelected();

	/// <summary>Opens the menu on Home, or closes it when it is open (the rp_help command).</summary>
	public static void Toggle() => DrnMenuShell.Toggle();

	/// <summary>Opens the menu from idle on a rail page. Never closes or replaces another screen.</summary>
	public static bool TryOpenPage( string id ) => DrnMenuShell.TryOpenPage( id );

	/// <summary>Shows a rail page: opens the menu from idle, or switches the open menu to it.</summary>
	public static bool ShowPage( string id ) => DrnMenuShell.ShowPage( id );

	/// <summary>True when the M menu is the active screen in this scene.</summary>
	public static bool IsOpen( Scene scene ) =>
		scene.IsValid() && CityOverlay.ActiveOverlay( scene ) is DrnMenuShell;

	/// <summary>The open M menu's root panel, or null when the menu is not the active screen.</summary>
	public static Panel OpenPanel( Scene scene ) =>
		scene.IsValid() && CityOverlay.ActiveOverlay( scene ) is DrnMenuShell menu ? menu.Panel : null;

#if !SERVER
	/// <summary>Opens the menu's Build workspace on a page (DrnBuild.Page).</summary>
	public static bool TryOpenBuild( DrnBuild.Page page = DrnBuild.Page.Guide ) => DrnMenuShell.TryOpenBuild( page );

	/// <summary>Opens the Inventory page for the inventory shortcut (GuideShortcut owns the key edge).</summary>
	public static bool TryOpenInventoryShortcut() => DrnMenuShell.TryOpenInventoryShortcut();

	/// <summary>Opens the Inventory page after a confirmed hotbar food item.</summary>
	public static void OpenMealShortcut( string product ) => DrnMenuShell.OpenMealShortcut( product );
#endif

	/// <summary>Before private replies or a report cover the menu: remember which menu control had focus.</summary>
	public static void RememberPageFocus( Scene scene ) => DrnMenuShell.RememberPageFocus( scene );

	/// <summary>After a cover closes: give focus back to the remembered menu control if the cover still holds it.</summary>
	public static void ResumeAfterCover( Scene scene, Panel replyRoot = null ) => DrnMenuShell.ResumeAfterCover( scene, replyRoot );

	/// <summary>The one-line hint that sends a door owner to the Property page.</summary>
	public static string PropertyAccessReturnHint() => DrnMenuShell.PropertyAccessReturnHint();
}
