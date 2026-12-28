public sealed partial class GameManager
{
	/// <summary>Request one active law by its exact ID, independent of page order.</summary>
	[ConCmd( "rp_law", Help = "Read an active law by exact ID. Browse current IDs with rp_laws." )]
	public static void ReadLawById( string id ) => Current?.RequestLawById( id );

	[Rpc.Host]
	private void RequestLawById( string id )
	{
#if SERVER
		ShowLawById( Rpc.Caller, id );
#endif
	}
}
