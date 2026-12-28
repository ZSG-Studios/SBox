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

	/// <summary>When the host last reported a deposit (RealTime); the HUD's pay ring restarts there.</summary>
	internal static double LastDeposit { get; private set; }

	/// <summary>A confirmed salary (or other) deposit into the local player's bank: "+$50 to bank".</summary>
	public static void BankDeposit( long amount )
	{
		if ( amount <= 0 ) return;
		LastDeposit = Sandbox.RealTime.NowDouble;
		DrnNotify.Show( DrnNotifyKind.Money, $"{DrnFormat.MoneyChange( amount )} to bank", icon: "account_balance", seconds: Seconds );
	}
}
#endif
