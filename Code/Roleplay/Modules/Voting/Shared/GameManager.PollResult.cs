public sealed partial class GameManager
{
	/// <summary>Request the latest available advisory result without casting a vote.</summary>
	[ConCmd( "rp_poll_result", Help = "Read the last advisory poll result while it remains available." )]
	public static void ReadPollResult() => Current?.RequestPollResult();

	[Rpc.Host]
	private void RequestPollResult()
	{
#if SERVER
		ShowPollResult( Rpc.Caller );
#endif
	}
}
