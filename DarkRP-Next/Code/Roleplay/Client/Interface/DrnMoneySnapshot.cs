#if !SERVER
namespace DarkRPNext.Client;

internal readonly record struct DrnMoneySnapshot( long? Cash, long? Bank, long? WalletOnly )
{
	internal static DrnMoneySnapshot Read( long? wallet )
	{
		var (cash, bank) = GameManager.LocalBankBalances;
		return cash.HasValue && bank.HasValue
			? new( cash, bank, null )
			: new( null, null, wallet );
	}

	// A single wallet occupies the HUD's first row and Home's Bank row.
	internal (long? Cash, long? Bank) Hud => (Cash ?? WalletOnly, Bank);
	internal (long? Cash, long? Bank) Home => (Cash, Bank ?? WalletOnly);
}
#endif
