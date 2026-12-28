using DarkRPNext.Client;

internal static class MoneySnapshotChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var saved = (GameManager.LocalBankBalances, GameManager.LocalHudEconomy, Connection.Local);
		DrnMoneySnapshot Read() => DrnMoneySnapshot.Read( GameManager.LocalHudEconomy.Wallet );
		try
		{
			Connection.Local = new Connection( 2461 );
			GameManager.LocalBankBalances = (35, 120);
			GameManager.LocalHudEconomy = (99, null, null);
			var pair = Read();
			check( pair == new DrnMoneySnapshot( 35, 120, null )
				&& pair.Hud == (35L, 120L) && pair.Home == (35L, 120L),
				"HUD and Home project the same complete banking pair" );

			GameManager.LocalBankBalances = (0, 0);
			var zero = Read();
			check( zero == new DrnMoneySnapshot( 0, 0, null )
				&& zero.Hud == (0L, 0L) && zero.Home == (0L, 0L),
				"zero balances remain visible and do not enable the wallet fallback" );

			GameManager.LocalBankBalances = default;
			var wallet = Read();
			check( wallet == new DrnMoneySnapshot( null, null, 99 )
				&& wallet.Hud == (99L, (long?)null) && wallet.Home == ((long?)null, 99L),
				"HUD and Home place the same single wallet amount in their respective display rows" );

			GameManager.LocalHudEconomy = (0, null, null);
			check( Read().WalletOnly == 0, "a zero single wallet remains distinct from a missing wallet" );
			GameManager.LocalHudEconomy = default;
			check( Read() == default, "withdrawing both sources leaves neither display with an amount" );

			// The real accessors scope balances to the local session. Model their output at turnover.
			Connection.Local = new Connection( 2462 );
			check( Read() == default, "the snapshot starts empty when the replacement owner has no balance reply" );
			GameManager.LocalBankBalances = (4, 11);
			var replacement = Read();
			check( replacement.Hud == (4L, 11L) && replacement.Home == (4L, 11L),
				"both displays project the replacement owner's current balance inputs" );
		}
		finally
		{
			(GameManager.LocalBankBalances, GameManager.LocalHudEconomy, Connection.Local) = saved;
		}
	}
}
