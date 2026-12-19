public sealed partial class GameManager
{
	/// <summary>Privately preview the current role's configured rate. This never issues a payment.</summary>
	[ConCmd( "rp_salary", Help = "Preview your job's configured gross salary. No payments are issued." )]
	public static void PreviewSalary() => Current?.RequestSalaryPreview();

	/// <summary>Request a private estimate for the current job. This never issues payment.</summary>
	internal static void PreviewSalaryLocalized( bool french ) => Current?.RequestLocalizedSalaryPreview( french );

	[Rpc.Host]
	private void RequestLocalizedSalaryPreview( bool french )
	{
#if SERVER
		ShowSalaryPreview( Rpc.Caller, french );
#endif
	}

	[Rpc.Host]
	private void RequestSalaryPreview()
	{
#if SERVER
		ShowSalaryPreview( Rpc.Caller );
#endif
	}

#if !SERVER
	private Guid lastSalaryNotice;
#endif

	/// <summary>
	/// Host to one player, after a confirmed salary payout: the net amount credited to their bank. The client shows
	/// HUD's "+$N to bank" notice once per payout receipt.
	/// </summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSalaryDeposit( Guid recipient, Guid receipt, int net )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || net <= 0 || receipt == Guid.Empty || receipt == lastSalaryNotice ) return;
		lastSalaryNotice = receipt;
		DarkRPNext.Client.DrnMoneyNotices.BankDeposit( net );
#endif
	}
}
