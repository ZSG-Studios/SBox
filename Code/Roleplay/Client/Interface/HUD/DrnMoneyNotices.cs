#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Short money notices in DarkRP Next's notice stack (DrnNotices). The client code that receives a confirmed
/// deposit calls these; the text and icon live here so every money notice reads the same.
/// </summary>
public static class DrnMoneyNotices
{
	private const float Seconds = 4;

	/// <summary>A confirmed salary (or other) deposit into the local player's bank: "+$50 to bank".</summary>
	public static void BankDeposit( long amount )
	{
		if ( amount <= 0 ) return;
		Notices.AddNotice( "account_balance", $"{DrnFormat.MoneyChange( amount )} to bank", Seconds );
	}
}
#endif
