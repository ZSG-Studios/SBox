public sealed partial class GameManager
{
	/// <summary>Request one private page of grants for the aimed property.</summary>
	[ConCmd( "rp_access_list", Help = "Aim at a property door you own to list access grants by page." )]
	public static void BrowsePropertyAccess( int page = 1 ) => Current?.RequestPropertyAccessList( page );

	[Rpc.Host]
	private void RequestPropertyAccessList( int page )
	{
#if SERVER
		ShowPropertyAccessList( Rpc.Caller, page );
#endif
	}
}
