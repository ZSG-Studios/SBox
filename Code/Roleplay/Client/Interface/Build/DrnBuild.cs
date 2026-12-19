#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Public entry to the Build area of the city menu. Callers (the Q menu Utilities button, the menu shell (DrnMenuShell),
/// addons) ask for a page; the city menu decides whether it can open now. Opening grants nothing:
/// every building action is still admitted by the host.
/// </summary>
public static partial class DrnBuild
{
	/// <summary>Build pages the city menu can show. Append only.</summary>
	public enum Page
	{
		/// <summary>Building guide, including the Costs and Refusals help.</summary>
		Guide,
		/// <summary>Construction catalogue. Shown only while the host approves building for this player.</summary>
		Construction,
		/// <summary>Physics gun options.</summary>
		Physics,
		/// <summary>Tool shortcuts.</summary>
		ToolShortcuts
	}

	/// <summary>
	/// Open the city menu on <paramref name="page"/>. True when the menu opened from idle and the page is queued:
	/// the Build workspace mounts over a few frames and shows the page within about 90 frames. A page the host
	/// does not offer now (Construction while building is unavailable) falls back to the Building guide.
	/// False when the menu cannot open: another menu or a text entry is active, there is no live session, or
	/// the language is not English (the workspace is the English shell). Never toggles a menu closed.
	/// </summary>
	public static bool TryOpen( Page page = Page.Guide )
	{
		if ( page is < Page.Guide or > Page.ToolShortcuts ) return false;
		var opened = false;
		OpenInCityMenu( page, ref opened );
		return opened;
	}

	// Implemented by Client UI in DrnMenuShell.BuildOpener.cs, which owns the menu shell and its Build routes.
	// Until then TryOpen returns false.
	static partial void OpenInCityMenu( Page page, ref bool opened );
}
#endif
