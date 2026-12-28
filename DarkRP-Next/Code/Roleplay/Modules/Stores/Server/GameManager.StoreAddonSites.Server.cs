using DarkRPNext;

// Addon store sites (DrnStoresApi): spawned beside the map file's sites, never saved; the file's id wins.
public sealed partial class GameManager
{
	private int storeAddonVersion;

	/// <summary>The map file's sites, then addon sites with an unused id, up to the map's site cap.</summary>
	private IEnumerable<StoreSiteSpec> ActiveStoreSites()
	{
		storeAddonVersion = DrnStoresApi.Version;
		if ( storeConfig is null ) return Enumerable.Empty<StoreSiteSpec>();
		var fileIds = new HashSet<string>( storeConfig.Sites.Select( x => x.Id ), StringComparer.Ordinal );
		return storeConfig.Sites.Concat( DrnStoresApi.Sites.Where( x => !fileIds.Contains( x.Id ) ) ).Take( StoreSites.MaxSites );
	}

	/// <summary>True when the site is in the map's store file (so staff edits to it can be saved).</summary>
	private bool StoreSiteSaved( StoreSpawn spawn ) => storeConfig?.Sites.Any( x => x.Id == spawn.Spec.Id ) == true;
}

public sealed partial class GameManager
{
	/// <summary>Store tick: respawn the stores when an addon registered or removed a site since they were placed.</summary>
	private void WatchStoreAddonSites()
	{
		if ( DrnStoresApi.Version != storeAddonVersion ) storeReload = true;
	}
}
