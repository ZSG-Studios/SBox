public sealed partial class GameManager
{
	/// <summary>Check a nearby handoff privately. This never moves or reserves items.</summary>
	[ConCmd( "rp_give_preview", Help = "Check only: rp_give_preview <account> <pack.product> <quantity 1-8> [french]" )]
	public static void PreviewInventoryGive( string recipientAccount, string id, int quantity, bool french = false ) =>
		Current?.RequestInventoryGivePreview( recipientAccount, id, quantity, french );

	[Rpc.Host]
	private void RequestInventoryGivePreview( string recipientAccount, string id, int quantity, bool french )
	{
#if SERVER
		ShowInventoryGivePreview( Rpc.Caller, recipientAccount, id, quantity, french );
#endif
	}

	/// <summary>Check only the player under the host eye trace. No items move.</summary>
	public static void PreviewNearbyInventoryGive( string id, int quantity, bool french ) =>
		Current?.RequestNearbyInventoryGivePreview( id, quantity, french );

	[Rpc.Host]
	private void RequestNearbyInventoryGivePreview( string id, int quantity, bool french )
	{
#if SERVER
		CheckInventoryGive( Rpc.Caller, null, id, quantity, french, true );
#endif
	}
}
