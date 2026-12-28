public sealed partial class GameManager
{
	/// <summary>Read a nearby map notice using the server's first visible hit.</summary>
	[ConCmd( "rp_read", Help = "Look directly at a nearby marked noticeboard and read its notice." )]
	public static void ReadNoticeboard() => Current?.RequestNoticeboard();

	[Rpc.Host]
	private void RequestNoticeboard()
	{
#if SERVER
		ShowNoticeboard( Rpc.Caller );
#endif
	}
}
