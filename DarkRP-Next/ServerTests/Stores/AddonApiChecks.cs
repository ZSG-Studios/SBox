using DarkRPNext;

// R-31: the addon store site API is run as it is (DrnStoresApi.Server.cs).
static class AddonApiChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var at = new Vector3( 100, 200, 0 );
		var before = DrnStoresApi.Version;
		check( DrnStoresApi.RegisterSite( "test.addon", "test.kiosk", DrnStoreKind.General, "Kiosk", at, 90 ) is null
			&& DrnStoresApi.Version > before && DrnStoresApi.Sites is [{ Id: "test.kiosk", Kind: DrnStoreKind.General }],
			"an addon registers a store site and the list moves on" );
		check( DrnStoresApi.RegisterSite( "bad id", "test.other", DrnStoreKind.General, "", at, 0 ) is not null
			&& DrnStoresApi.RegisterSite( "test.addon", "Not An Id", DrnStoreKind.General, "", at, 0 ) is not null
			&& DrnStoresApi.RegisterSite( "test.addon", "test.nan", DrnStoreKind.General, "", new Vector3( float.NaN, 0, 0 ), 0 ) is not null
			&& DrnStoresApi.Sites.Count == 1, "a bad addon id, site id or position is refused" );
		Networking.IsHost = false;
		check( DrnStoresApi.RegisterSite( "test.addon", "test.client", DrnStoreKind.General, "", at, 0 ) is not null
			&& !DrnStoresApi.UnregisterSite( "test.kiosk" ) && DrnStoresApi.UnregisterAddon( "test.addon" ) == 0, "a client changes nothing" );
		Networking.IsHost = true;
		DrnStoresApi.RegisterSite( "test.second", "test.stall", DrnStoreKind.Hardware, "Stall", at, 0 );
		check( DrnStoresApi.UnregisterAddon( "test.addon" ) == 1 && DrnStoresApi.Sites is [{ Id: "test.stall" }],
			"unloading an addon removes only its sites" );
		check( DrnStoresApi.UnregisterSite( "test.stall" ) && !DrnStoresApi.UnregisterSite( "test.stall" ) && DrnStoresApi.Sites.Count == 0,
			"a site is removed once" );
	}
}
