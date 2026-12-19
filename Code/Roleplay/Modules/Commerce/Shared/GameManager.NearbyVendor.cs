public sealed partial class GameManager
{
	/// <summary>
	/// Retired: hidden map vendor markers (VendorMarker) are gone; stores are real NPC and staff counters (Stores' DrnStoreSite).
	/// Kept only so existing callers compile; the host answers with a pointer to the stores.
	/// </summary>
	public static void BrowseNearbyVendor( int page = 1 ) => Current?.RequestNearbyVendor( page );

	[Rpc.Host]
	private void RequestNearbyVendor( int page )
	{
#if SERVER
		if ( Application.IsDedicatedServer && Rpc.Caller is { } caller && ProfileReady( caller ) )
			Reply( caller, "Walk up to a store counter and press Use to shop." );
#endif
	}
}
