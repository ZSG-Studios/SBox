#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

public static partial class DrnBuild
{
	static partial void OpenInCityMenu( Page page, ref bool opened ) => opened = DrnMenuShell.TryOpenBuild( page );
}

public partial class DrnMenuShell
{
	// The Build workspace mounts over a few frames (Home lays out, then the shell attaches), so a
	// request opens Home now and is served from OnUpdate until the page shows or the window passes.
	private static DrnBuild.Page? buildRequest;
	private static int buildRequestFrames;
	private const int BuildRequestWindow = 90;

	/// <summary>
	/// Opens the city menu from idle on a Build page: Guide is "Building guide", Physics is "Physics gun",
	/// ToolShortcuts is "Tool shortcuts", Construction is the catalogue offer. Never toggles a menu closed.
	/// True when the menu opened and the page is on its way. Construction falls back to the Building guide
	/// when the host offers nothing.
	/// </summary>
	internal static bool TryOpenBuild( DrnBuild.Page page = DrnBuild.Page.Guide )
	{
		if ( page is < DrnBuild.Page.Guide or > DrnBuild.Page.ToolShortcuts ) return false;
		// The workspace is the English shell; other languages keep the Home topic.
		if ( !EnglishNavigation( Game.Language?.SelectedCode ) ) return false;
		buildRequest = null;
		// Already open on the shell (the Help page's Building guide): switch to Build in place.
		if ( ActiveOverlay( Game.ActiveScene ) is DrnMenuShell open && open.atHome && open.workspaceVisit == null )
		{
			buildRequest = page;
			buildRequestFrames = 0;
			return true;
		}
		if ( !OpenFromIdle<DrnMenuShell>( Toggle ) ) return false;
		buildRequest = page;
		buildRequestFrames = 0;
		return true;
	}

	private void ServeBuildRequest()
	{
		if ( buildRequest is not { } want ) return;
		if ( ++buildRequestFrames > BuildRequestWindow || !ReferenceEquals( ActiveOverlay( Scene ), this ) )
		{
			buildRequest = null;
			return;
		}
		if ( workspaceVisit is not { } work )
		{
			// The workspace needs Home's frame (its rail) laid out; no Building guide button is required.
			if ( editingColors != null ) RetireColors();
			if ( !atHome || visit == null || !homeRail.IsValid() || homeRail.Box.Rect.Height <= 0 ) return;
			OpenWorkspace( visit, helpEpoch, true );
			return;
		}
		if ( !WorkspaceCurrent( work ) || work.Shell?.CurrentPage is not { Current: true } page ) return;
		// The shell starts in the Build area on the Building guide.
		if ( want == DrnBuild.Page.Guide ) { buildRequest = null; return; }
		var route = want switch
		{
			DrnBuild.Page.Physics => work.Physics?.Route,
			DrnBuild.Page.ToolShortcuts => work.Tools?.Route,
			DrnBuild.Page.Construction => work.Published?.Route,
			_ => null,
		};
		if ( route == null )
		{
			// The construction offer appears after the guide polls the host; keep waiting for it.
			if ( want != DrnBuild.Page.Construction ) buildRequest = null;
			return;
		}
		if ( page.Initial?.Destination.Id == route.Id ) { buildRequest = null; return; }
		if ( page.Row( route.Id ) is { } row && page.Open( row ) ) buildRequest = null;
	}
}
#endif
