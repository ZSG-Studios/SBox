public sealed partial class GameManager
{
	/// <summary>Stand under your current public display name during nominations.</summary>
	[ConCmd( "rp_candidate", Help = "Nominate yourself for Mayor." )]
	public static void StandForElection() => Current?.RequestNomination();

	[Rpc.Host]
	private void RequestNomination()
	{
#if SERVER
		StandForOffice( Rpc.Caller );
#endif
	}
}
