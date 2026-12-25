using DarkRPNext;

// Keeps the stores through a whole-map cleanup. Cleanup restores only what the map file made, so it would delete every
// counter, clerk, shelf and car lot. The objects are kept rather than rebuilt because a counter's key is what open offers,
// trades, deliveries and unsettled payments use to find their store.
public sealed partial class GameManager
{
	/// <summary>Host: every object the stores on this map placed. Clerks already walking out are left to the cleanup.</summary>
	internal HashSet<GameObject> StoreObjects()
	{
		var placed = new HashSet<GameObject>();
		void Add( GameObject go ) { if ( go.IsValid() ) placed.Add( go ); }
		foreach ( var spawn in storeSpawns )
		{
			if ( spawn.Site.IsValid() ) Add( spawn.Site.GameObject );
			Add( spawn.Clerk );
			foreach ( var shelf in spawn.Shelves ) if ( shelf.IsValid() ) Add( shelf.GameObject );
			Add( spawn.LotSign );
			Add( spawn.LotBollards );
			foreach ( var car in spawn.LotCars ) Add( car );
		}
		return placed;
	}
}

namespace DarkRPNext
{
	internal sealed partial class DrnStoresSystem : ICleanupEvents
	{
		void ICleanupEvents.OnCleaningUp( CleanupEvent e )
		{
			// A cleanup of one player's objects never lists store objects: they have no owner.
			if ( e.Client is not null || e.Objects is null || !Networking.IsHost
				|| GameManager.Current is not { } manager || manager.Scene != Scene ) return;
			var placed = manager.StoreObjects();
			e.Objects.RemoveAll( placed.Contains );
		}
	}
}
