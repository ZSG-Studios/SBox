using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Keeps the fitted city out of a whole-map cleanup. Cleanup restores only what the map file made, so it would delete
/// every fitted door, window, ladder and jail point until the map reloads.
/// </summary>
internal sealed partial class DowntownOverlay : ICleanupEvents
{
	void ICleanupEvents.OnCleaningUp( CleanupEvent e )
	{
		if ( e.Client is not null || e.Objects is null || !Networking.IsHost || bound is null ) return;
		var fitted = new HashSet<GameObject>( roots );
#if SANDBOX
		fitted.UnionWith( garageRoots );
#endif
		fitted.UnionWith( ladderRoots );
		fitted.UnionWith( openLadderRoots );
		e.Objects.RemoveAll( go => fitted.Contains( go ) || go.IsValid() && go.GetComponent<CustodyPointMarker>().IsValid() );
	}
}
