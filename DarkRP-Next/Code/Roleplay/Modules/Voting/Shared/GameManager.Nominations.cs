public sealed partial class GameManager
{
	/// <summary>Request election progress without standing for office or voting.</summary>
	[ConCmd( "rp_election_status", Help = "Read the current election phase and your nomination status." )]
	public static void ReadElectionStatus() => Current?.RequestElectionStatus();

	/// <summary>Withdraw only your own candidacy while nominations are open.</summary>
	[ConCmd( "rp_candidate_withdraw", Help = "Withdraw your nomination before the election ballot opens." )]
	public static void WithdrawFromElection() => Current?.RequestNominationWithdrawal();

	[Rpc.Host]
	private void RequestElectionStatus()
	{
#if SERVER
		ShowElectionStatus( Rpc.Caller );
#endif
	}

	[Rpc.Host]
	private void RequestNominationWithdrawal()
	{
#if SERVER
		WithdrawNomination( Rpc.Caller );
#endif
	}
}
