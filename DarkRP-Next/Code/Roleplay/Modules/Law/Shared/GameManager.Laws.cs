public sealed partial class GameManager
{
	/// <summary>Read one current city law in enactment order.</summary>
	[ConCmd( "rp_laws", Help = "Read current laws one at a time, starting with rp_laws 1." )]
	public static void BrowseLaws( int page = 1 ) => Current?.RequestLaw( page );

	[Rpc.Host]
	private void RequestLaw( int page )
	{
#if SERVER
		ShowLaw( Rpc.Caller, page );
#endif
	}
}
